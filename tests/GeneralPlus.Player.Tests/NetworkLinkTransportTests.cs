// SPDX-License-Identifier: GPL-2.0-or-later
using System.Net;
using System.Net.Sockets;
using GeneralPlus.Hosting;
using Xunit;

namespace GeneralPlus.Player.Tests;

/// <summary>The link between two players, over this computer's own network.</summary>
public sealed class NetworkLinkTransportTests
{
    [Fact]
    public async Task PlayersFindEachOtherAndExchangePacketsInOrder()
    {
        int port = FreePort();
        var joinStatus = new List<LinkState>();
        // The search comes first: it goes on until somebody hosts.
        using var join = NetworkLinkTransport.Start(host: false, status => joinStatus.Add(status.State), port);
        using var host = NetworkLinkTransport.Start(host: true, _ => { }, port);
        await Until(() => host.Connected && join.Connected);
        Assert.Equal([LinkState.Searching, LinkState.Connected], joinStatus);

        var heard = new List<byte[]>();
        join.Received += packet =>
        {
            lock (heard)
            {
                heard.Add(packet);
            }
        };
        byte[][] sent = [.. Enumerable.Range(1, 200).Select(length => Enumerable.Repeat((byte)length, length).ToArray())];
        foreach (byte[] packet in sent)
        {
            host.Send(packet);
        }
        await Until(() =>
        {
            lock (heard)
            {
                return heard.Count == sent.Length;
            }
        });
        Assert.Equal(sent, heard);
    }

    [Fact]
    public async Task ALostPlayerIsReportedOnceAndAClosedLinkReportsNothing()
    {
        int port = FreePort();
        var hostStatus = new List<LinkState>();
        var joinStatus = new List<LinkState>();
        using var host = NetworkLinkTransport.Start(host: true, status => hostStatus.Add(status.State), port);
        var join = NetworkLinkTransport.Start(host: false, status => joinStatus.Add(status.State), port);
        await Until(() => host.Connected && join.Connected);
        join.Dispose();
        await Until(() => !host.Connected);
        host.Send([1]);
        Assert.Equal([LinkState.Hosting, LinkState.Connected, LinkState.Failed], hostStatus);
        Assert.Equal([LinkState.Searching, LinkState.Connected], joinStatus);

        // The port is free again at once.
        using var again = NetworkLinkTransport.Start(host: true, _ => { }, port);
    }

    [Fact]
    public async Task AnotherProgramOnThePortIsTurnedAway()
    {
        int port = FreePort();
        using var host = NetworkLinkTransport.Start(host: true, _ => { }, port);
        using (var stranger = new TcpClient())
        {
            await stranger.ConnectAsync(IPAddress.Loopback, port, TestContext.Current.CancellationToken);
            await stranger.GetStream().WriteAsync("GET / HT"u8.ToArray(), TestContext.Current.CancellationToken);
            await Task.Delay(100, TestContext.Current.CancellationToken);
            Assert.False(host.Connected);
        }
        using var join = NetworkLinkTransport.Start(host: false, _ => { }, port);
        await Until(() => host.Connected && join.Connected);
    }

    [Fact]
    public void OnlyOneWindowHosts()
    {
        int port = FreePort();
        using var host = NetworkLinkTransport.Start(host: true, _ => { }, port);
        Assert.Throws<EmulatorHostException>(() => NetworkLinkTransport.Start(host: true, _ => { }, port));
    }

    // The link uses the port for TCP and UDP, and Windows reserves blocks of ports for one alone.
    private static int FreePort()
    {
        while (true)
        {
            using var listener = new TcpListener(IPAddress.Any, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            try
            {
                using var search = new UdpClient(new IPEndPoint(IPAddress.Any, port));
                return port;
            }
            catch (SocketException)
            {
                // Not free for UDP: try the next one.
            }
        }
    }

    private static async Task Until(Func<bool> condition)
    {
        for (int attempt = 0; attempt < 500 && !condition(); attempt++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
        Assert.True(condition());
    }
}
