// SPDX-License-Identifier: GPL-2.0-or-later
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

// Finding a hosting player on this computer or the local network.
internal sealed partial class NetworkLinkTransport
{
    private static readonly TimeSpan SearchInterval = TimeSpan.FromSeconds(1);

    private Func<Task<TcpClient>> OpenSearch()
    {
        UdpClient search;
        try
        {
            search = new UdpClient(new IPEndPoint(IPAddress.Any, 0)) { EnableBroadcast = true };
        }
        catch (SocketException exception)
        {
            _closing.Dispose();
            throw new EmulatorHostException($"The network could not be searched: {exception.Message}");
        }
        Report(new LinkStatus(LinkState.Searching, "Looking for the player who invites…"));
        return () => FindAsync(search);
    }

    private async Task<TcpClient> FindAsync(UdpClient search)
    {
        using (search)
        {
            _ = AskAsync(search);
            while (true)
            {
                if (await HearAsync(search) is { } host && await ConnectAsync(host) is { } client)
                {
                    return client;
                }
            }
        }
    }

    private async Task AskAsync(UdpClient search)
    {
        try
        {
            while (true)
            {
                foreach (IPAddress address in SearchAddresses())
                {
                    try
                    {
                        await search.SendAsync(Greeting.ToArray(), new IPEndPoint(address, _port), _closing.Token);
                    }
                    catch (SocketException)
                    {
                        // A network that refuses broadcasts; the others may not.
                    }
                }
                await Task.Delay(SearchInterval, _closing.Token);
            }
        }
        catch (Exception exception) when (exception is ObjectDisposedException or OperationCanceledException)
        {
            // Found, or closed.
        }
    }

    // The address of a host that answered, or null for anything else.
    private async Task<IPAddress?> HearAsync(UdpClient search)
    {
        try
        {
            UdpReceiveResult answer = await search.ReceiveAsync(_closing.Token);
            return answer.Buffer.AsSpan().SequenceEqual(Greeting) ? answer.RemoteEndPoint.Address : null;
        }
        catch (SocketException)
        {
            // Windows reports here that an address asked before has nobody listening.
            return null;
        }
    }

    private async Task<TcpClient?> ConnectAsync(IPAddress host)
    {
        var client = new TcpClient(AddressFamily.InterNetwork);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
            timeout.CancelAfter(GreetingTimeout);
            await client.ConnectAsync(host, _port, timeout.Token);
            if (await GreetAsync(client))
            {
                return client;
            }
        }
        catch (Exception exception) when (exception is SocketException or OperationCanceledException)
        {
            // Somebody else joined first, or a firewall is in the way: keep looking.
        }
        client.Dispose();
        _closing.Token.ThrowIfCancellationRequested();
        return null;
    }

    // This computer, and every network it is on: the general broadcast address reaches
    // only one of them on Windows.
    private static IEnumerable<IPAddress> SearchAddresses()
    {
        yield return IPAddress.Loopback;
        foreach (NetworkInterface network in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (network.OperationalStatus != OperationalStatus.Up || network.NetworkInterfaceType == NetworkInterfaceType.Loopback)
            {
                continue;
            }
            foreach (UnicastIPAddressInformation address in network.GetIPProperties().UnicastAddresses)
            {
                if (address.Address.AddressFamily == AddressFamily.InterNetwork)
                {
                    yield return Broadcast(address.Address, address.IPv4Mask);
                }
            }
        }
    }

    private static IPAddress Broadcast(IPAddress address, IPAddress mask)
    {
        byte[] bytes = address.GetAddressBytes();
        byte[] network = mask.GetAddressBytes();
        for (int index = 0; index < bytes.Length; index++)
        {
            bytes[index] |= (byte)~network[index];
        }
        return new IPAddress(bytes);
    }
}
