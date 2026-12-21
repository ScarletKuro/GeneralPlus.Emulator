// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using Android.Bluetooth;
using Android.Content;
using GeneralPlus.Devices;
using GeneralPlus.Interface;
using Java.Util;

namespace GeneralPlus.Mobile;

/// <summary>
/// A device link between two phones over Bluetooth LE: one hosts a GATT
/// service and advertises it, the other scans for it and connects.
/// </summary>
/// <remarks>
/// Packets travel as chunks of at most the negotiated MTU (<see cref="LinkPacketWriter"/>),
/// so a chunk that a phone loses costs only the packets in it. One GATT
/// operation is in flight at a time and the next starts when it completes. The
/// joiner writes to the characteristic and the host notifies through it. Callbacks arrive on
/// Bluetooth threads; <see cref="Received"/> is raised on them.
/// </remarks>
internal sealed partial class BleLinkTransport : ILinkTransport, IDisposable
{
    private static readonly UUID ServiceId = UUID.FromString("8c4e2d10-6b5a-4f0e-9a37-3e1d7c5b9a01")!;
    private static readonly UUID DataId = UUID.FromString("8c4e2d11-6b5a-4f0e-9a37-3e1d7c5b9a01")!;
    private static readonly UUID ClientConfigurationId = UUID.FromString("00002902-0000-1000-8000-00805f9b34fb")!;
    // Each chunk fits one link-layer packet (251 bytes with data length extension).
    // A phone that negotiated 517 stalled on 512-byte values; a few kilobytes per
    // second is all the link needs.
    private const int RequestedMtu = 247;
    // ATT write and notification headers take three bytes of the MTU.
    private const int AttributeHeader = 3;

    // Chunks stay within the requested MTU even if the other side negotiates more.
    private const int MaximumChunk = RequestedMtu - AttributeHeader;

    private readonly Context _context;
    private readonly BluetoothAdapter _adapter;
    private readonly Action<LinkStatus> _status;
    private readonly Lock _gate = new();
    private readonly LinkPacketWriter _outgoing = new();
    private readonly LinkPacketReader _incoming = new();
    private int _payload = 23 - AttributeHeader;
    private bool _ready;
    private bool _writing;
    private bool _disposed;
    private int _failedWrites;
    private long _writeStarted;
    private int _lostCompletions;

    // Some phones report notifications sent late or never. Notifications have no busy
    // state in the framework, so after this long the host sends the next one anyway.
    // (Client writes do: there a lost completion refuses every later write.)
    private static readonly TimeSpan NotificationTimeout = TimeSpan.FromMilliseconds(50);
    private long _bytesSent;
    private long _bytesReceived;

    private BleLinkTransport(Context context, BluetoothAdapter adapter, Action<LinkStatus> status)
    {
        _context = context;
        _adapter = adapter;
        _status = status;
    }

    public event Action<byte[]>? Received;

    /// <summary>Whether the link is open and packets reach the other device.</summary>
    public bool Connected
    {
        get
        {
            lock (_gate)
            {
                return _ready;
            }
        }
    }

    /// <summary>Starts hosting or joining; progress arrives through <paramref name="status"/>.</summary>
    /// <exception cref="EmulatorHostException">Bluetooth is unavailable or off.</exception>
    public static BleLinkTransport Start(Context context, bool host, Action<LinkStatus> status)
    {
        var manager = context.GetSystemService(Context.BluetoothService) as BluetoothManager;
        BluetoothAdapter adapter = manager?.Adapter ?? throw new EmulatorHostException("This phone has no Bluetooth.");
        if (!adapter.IsEnabled)
        {
            throw new EmulatorHostException("Turn Bluetooth on to link.");
        }
        var transport = new BleLinkTransport(context, adapter, status);
        if (host)
        {
            transport.StartHosting(manager);
        }
        else
        {
            transport.StartJoining();
        }
        return transport;
    }

    public void Send(byte[] packet)
    {
        lock (_gate)
        {
            if (!_ready || packet.Length > ushort.MaxValue)
            {
                return;
            }
            _outgoing.Enqueue(packet);
            SendNext();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            _ready = false;
            _outgoing.Reset();
        }
        StopHosting();
        StopJoining();
    }

    // Called with _gate held: start the next write if none is in flight.
    private void SendNext()
    {
        if (_writing && _server is not null && Stopwatch.GetElapsedTime(_writeStarted) > NotificationTimeout)
        {
            _writing = false;
            _lostCompletions++;
        }
        if (!_ready || _writing || _outgoing.NextChunk(_payload) is not { } chunk)
        {
            return;
        }
        if (Write(chunk))
        {
            _outgoing.Advance(chunk);
            _writing = true;
            _writeStarted = Stopwatch.GetTimestamp();
            _bytesSent += chunk.Length;
        }
        else if (_failedWrites++ % 100 == 0)
        {
            Log($"write refused ({_failedWrites} so far, {_outgoing.PendingBytes} bytes queued)");
        }
    }

    // A write or notification completed: send what has queued meanwhile.
    private void Written()
    {
        lock (_gate)
        {
            _writing = false;
            SendNext();
        }
    }

    // Bytes from the other device: emit every complete packet.
    private void Arrived(byte[] chunk)
    {
        IReadOnlyList<byte[]> packets;
        lock (_gate)
        {
            _bytesReceived += chunk.Length;
            packets = _incoming.Read(chunk);
        }
        foreach (byte[] packet in packets)
        {
            Received?.Invoke(packet);
        }
    }

    /// <summary>Describes the traffic since the previous call, for the link log.</summary>
    public string TakeStatistics()
    {
        lock (_gate)
        {
            string text = $"{_bytesSent} bytes sent, {_bytesReceived} received, {_outgoing.PendingBytes} queued, {_failedWrites} writes refused, {_lostCompletions} completions late, {_incoming.Losses} chunk losses";
            _bytesSent = 0;
            _bytesReceived = 0;
            return text;
        }
    }

    // Link events go to logcat under this tag, so a failing link can be diagnosed.
    // Warning level, because some vendors drop informational logs from apps.
    private const string LogTag = "GeneralPlusLink";

    internal static void Log(string message)
    {
        Android.Util.Log.Warn(LogTag, message);
    }

    // connection: the joiner's connection the link opens on, so a late callback from a
    // connection the watchdog has replaced cannot open it; null for the host.
    private void Open(int mtu, BluetoothGatt? connection = null)
    {
        Log($"open: MTU {mtu}");
        lock (_gate)
        {
            if (_disposed || (connection is not null && connection != _gatt))
            {
                return;
            }
            _payload = PayloadFor(mtu);
            _ready = true;
            _writing = false;
            _outgoing.Reset();
            _incoming.Reset();
            _status(new LinkStatus(LinkState.Connected, "Linked. Start the game's link on both devices."));
        }
    }

    // Statuses are published under the lock that guards the state they describe, so a
    // late report from a replaced connection cannot follow its replacement's. The host
    // only records the status and raises an event; it never waits on another thread.
    private void Report(LinkStatus status)
    {
        lock (_gate)
        {
            if (!_disposed)
            {
                _status(status);
            }
        }
    }

    // connection: as for Open, the joiner's connection reporting the failure; a late
    // failure from a connection the watchdog has replaced leaves the link alone.
    private void Lost(string message, BluetoothGatt? connection = null)
    {
        lock (_gate)
        {
            if (connection is not null && connection != _gatt)
            {
                return;
            }
            _ready = false;
            _writing = false;
            if (!_disposed)
            {
                _status(new LinkStatus(LinkState.Failed, message));
            }
        }
        Log($"lost: {message}");
    }

    private void SetMtu(int mtu)
    {
        Log($"MTU {mtu}");
        lock (_gate)
        {
            _payload = PayloadFor(mtu);
        }
    }

    private static int PayloadFor(int mtu)
    {
        return Math.Clamp(mtu - AttributeHeader, 20, MaximumChunk);
    }

    private bool Write(byte[] chunk)
    {
        return _server is not null ? Notify(chunk) : WriteToHost(chunk);
    }
}
