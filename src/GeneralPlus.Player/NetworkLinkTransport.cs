// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Net.Sockets;
using System.Threading.Channels;
using GeneralPlus.Devices;
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

/// <summary>
/// Joins two players over the local network. The joining one finds the hosting one by a
/// broadcast, then link packets travel over TCP, each behind its 16-bit length.
/// </summary>
internal sealed partial class NetworkLinkTransport : ILinkTransport, IDisposable
{
    /// <summary>The port a hosting player answers on, for both the search and the link.</summary>
    public const int DefaultPort = 47951;

    // Link packets stay near 400 bytes; anything much longer is not from this program.
    private const int LongestPacket = 4096;
    // About half a minute of packets: the other side has stopped reading.
    private const int LongestQueue = 1024;
    private const int LengthSize = 2;
    private static readonly TimeSpan GreetingTimeout = TimeSpan.FromSeconds(5);

    private readonly int _port;
    private readonly Action<LinkStatus> _status;
    private readonly CancellationTokenSource _closing = new();
    private readonly Channel<byte[]> _outgoing = Channel.CreateBounded<byte[]>(
        new BoundedChannelOptions(LongestQueue) { SingleReader = true });
    private readonly Lock _gate = new();
    private bool _finished;
    private volatile bool _connected;

    private NetworkLinkTransport(int port, Action<LinkStatus> status)
    {
        _port = port;
        _status = status;
    }

    /// <summary>Raised on a background thread with each packet from the other player.</summary>
    public event Action<byte[]>? Received;

    /// <summary>Whether the other player is connected.</summary>
    public bool Connected => _connected;

    // Tells this program and link format apart from others on the port.
    private static ReadOnlySpan<byte> Greeting => "GPLINK01"u8;

    /// <summary>Host a link or look for one; <paramref name="status"/> is called from background threads.</summary>
    /// <exception cref="EmulatorHostException">The port is taken, or there is no network.</exception>
    public static NetworkLinkTransport Start(bool host, Action<LinkStatus> status, int port = DefaultPort)
    {
        var transport = new NetworkLinkTransport(port, status);
        Func<Task<TcpClient>> connect = host ? transport.OpenHost() : transport.OpenSearch();
        _ = Task.Run(() => transport.RunAsync(connect));
        return transport;
    }

    /// <inheritdoc/>
    public void Send(byte[] packet)
    {
        if (_connected && !_outgoing.Writer.TryWrite(packet))
        {
            Finish("The other player stopped answering.");
        }
    }

    /// <summary>Close the link without reporting it.</summary>
    public void Dispose() => Finish(null);

    private async Task RunAsync(Func<Task<TcpClient>> connect)
    {
        try
        {
            using TcpClient client = await connect();
            client.NoDelay = true;
            NetworkStream stream = client.GetStream();
            _connected = true;
            Report(new LinkStatus(LinkState.Connected, "Linked. Start the game's link on both devices."));
            // Either ends when the connection does, which ends the other.
            await await Task.WhenAny(SendAsync(stream), ReceiveAsync(stream));
        }
        catch (Exception exception) when (exception is IOException or SocketException or InvalidDataException
            or OperationCanceledException or ObjectDisposedException)
        {
            Finish(exception is SocketException ? $"The network failed: {exception.Message}" : "The other player left the link.");
        }
    }

    private async Task SendAsync(NetworkStream stream)
    {
        await foreach (byte[] packet in _outgoing.Reader.ReadAllAsync(_closing.Token))
        {
            var frame = new byte[LengthSize + packet.Length];
            BinaryPrimitives.WriteUInt16LittleEndian(frame, checked((ushort)packet.Length));
            packet.CopyTo(frame, LengthSize);
            await stream.WriteAsync(frame, _closing.Token);
        }
    }

    private async Task ReceiveAsync(NetworkStream stream)
    {
        var length = new byte[LengthSize];
        while (true)
        {
            await stream.ReadExactlyAsync(length, _closing.Token);
            var packet = new byte[BinaryPrimitives.ReadUInt16LittleEndian(length)];
            if (packet.Length > LongestPacket)
            {
                throw new InvalidDataException("The link packet is too long.");
            }
            await stream.ReadExactlyAsync(packet, _closing.Token);
            Received?.Invoke(packet);
        }
    }

    // Both sides greet at once and read the other's greeting; false for another program.
    private async Task<bool> GreetAsync(TcpClient client)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        timeout.CancelAfter(GreetingTimeout);
        try
        {
            NetworkStream stream = client.GetStream();
            await stream.WriteAsync(Greeting.ToArray(), timeout.Token);
            var answer = new byte[Greeting.Length];
            await stream.ReadExactlyAsync(answer, timeout.Token);
            return answer.AsSpan().SequenceEqual(Greeting);
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException)
        {
            _closing.Token.ThrowIfCancellationRequested();
            return false;
        }
    }

    private void Report(LinkStatus status)
    {
        lock (_gate)
        {
            if (!_finished)
            {
                _status(status);
            }
        }
    }

    // The first end counts: a closed link reports nothing more.
    private void Finish(string? message)
    {
        lock (_gate)
        {
            if (_finished)
            {
                return;
            }
            _finished = true;
            _connected = false;
            if (message is not null)
            {
                _status(new LinkStatus(LinkState.Failed, message));
            }
        }
        _closing.Cancel();
    }
}
