// SPDX-License-Identifier: GPL-2.0-or-later
using System.Net;
using System.Net.Sockets;
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

// Waiting for another player, and answering its search.
internal sealed partial class NetworkLinkTransport
{
    private Func<Task<TcpClient>> OpenHost()
    {
        var listener = new TcpListener(IPAddress.Any, _port) { ExclusiveAddressUse = true };
        UdpClient? search = null;
        try
        {
            listener.Start();
            search = new UdpClient(new IPEndPoint(IPAddress.Any, _port));
        }
        catch (SocketException exception)
        {
            listener.Stop();
            _closing.Dispose();
            throw new EmulatorHostException(exception.SocketErrorCode == SocketError.AddressAlreadyInUse
                ? "Another window on this computer is already hosting."
                : $"The link could not be hosted: {exception.Message}");
        }
        Report(new LinkStatus(LinkState.Hosting, "Waiting for the other player to join…"));
        return () => AcceptAsync(listener, search);
    }

    private async Task<TcpClient> AcceptAsync(TcpListener listener, UdpClient search)
    {
        // Both close once somebody has joined: a link is between two.
        using (listener)
        using (search)
        {
            _ = AnswerSearchesAsync(search);
            while (true)
            {
                TcpClient client = await listener.AcceptTcpClientAsync(_closing.Token);
                if (await GreetAsync(client))
                {
                    return client;
                }
                client.Dispose();
            }
        }
    }

    private async Task AnswerSearchesAsync(UdpClient search)
    {
        while (true)
        {
            try
            {
                UdpReceiveResult question = await search.ReceiveAsync(_closing.Token);
                if (question.Buffer.AsSpan().SequenceEqual(Greeting))
                {
                    await search.SendAsync(Greeting.ToArray(), question.RemoteEndPoint, _closing.Token);
                }
            }
            catch (SocketException) when (search.Client is { IsBound: true })
            {
                // A searching player that has gone is reported on the next receive.
            }
            catch (Exception exception) when (exception is ObjectDisposedException or OperationCanceledException or SocketException)
            {
                return;
            }
        }
    }
}
