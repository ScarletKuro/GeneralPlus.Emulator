// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics.CodeAnalysis;
using System.Threading.Channels;
using Android.Content;
using Android.Net;
using Android.Runtime;
using GeneralPlus.Devices;
using GeneralPlus.Hosting;
using Microsoft.JSInterop;

namespace GeneralPlus.Mobile;

/// <summary>
/// Joins two players over the internet through the WebView's WebRTC (internet-link.js). Its
/// script is only called on the main thread, which serializes calls into the page.
/// </summary>
public sealed class InternetLinkTransport : ILinkTransport, IDisposable
{
    private const string Path = "./_content/GeneralPlus.Interface/js/internet-link.js";
    private readonly Action<LinkStatus> _status;
    private readonly DotNetObjectReference<InternetLinkTransport> _self;
    private readonly Channel<byte[]> _outgoing = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true });
    private IJSObjectReference? _link;
    private volatile bool _connected;

    [DynamicDependency(nameof(Report))]
    [DynamicDependency(nameof(Receive))]
    private InternetLinkTransport(Action<LinkStatus> status)
    {
        _status = status;
        _self = DotNetObjectReference.Create(this);
    }

    /// <inheritdoc/>
    public event Action<byte[]>? Received;

    /// <summary>Whether the other player is connected.</summary>
    public bool Connected => _connected;

    /// <summary>Prepares a link in the interface's page. Main thread only, as the methods below.</summary>
    public static async Task<InternetLinkTransport> CreateAsync(IJSRuntime page, Action<LinkStatus> status)
    {
        var transport = new InternetLinkTransport(status);
        try
        {
            await using IJSObjectReference module = await page.InvokeAsync<IJSObjectReference>("import", Path);
            transport._link = await module.InvokeAsync<IJSObjectReference>("createLink", transport._self, OwnAddress());
        }
        catch (JSException exception)
        {
            transport._self.Dispose();
            throw new EmulatorHostException("This device's WebView cannot link over the internet. Update Android System WebView and try again.", exception);
        }
        _ = transport.SendQueuedAsync(transport._link);
        return transport;
    }

    /// <summary>Starts the link; gives the invite code.</summary>
    public Task<string> InviteAsync() => CallAsync("invite");

    /// <summary>Joins by an invite code; gives the reply code.</summary>
    public Task<string> AnswerAsync(string invite) => CallAsync("answer", invite);

    /// <summary>Opens the link with the other player's reply code.</summary>
    public Task AcceptAsync(string reply) => CallAsync("accept", reply);

    /// <inheritdoc/>
    public void Send(byte[] packet)
    {
        if (_connected)
        {
            _outgoing.Writer.TryWrite(packet);
        }
    }

    /// <summary>The page reports the link's progress.</summary>
    [JSInvokable]
    public void Report(string state, string message)
    {
        var status = new LinkStatus(Enum.Parse<LinkState>(state), message);
        _connected = status.State == LinkState.Connected;
        _status(status);
    }

    /// <summary>The page passes on a packet from the other player.</summary>
    [JSInvokable]
    public void Receive(byte[] packet) => Received?.Invoke(packet);

    /// <inheritdoc/>
    public void Dispose()
    {
        _connected = false;
        // Ends SendQueuedAsync, which closes the page's side.
        _outgoing.Writer.TryComplete();
    }

    // The device's IPv4 address on the network it uses, or null.
    private static string? OwnAddress()
    {
        ConnectivityManager? networks = Platform.AppContext.GetSystemService(Context.ConnectivityService).JavaCast<ConnectivityManager>();
        LinkProperties? properties = networks?.GetLinkProperties(networks.ActiveNetwork);
        return properties?.LinkAddresses
            .Select(link => link.Address)
            .OfType<Java.Net.Inet4Address>()
            .FirstOrDefault()?.HostAddress;
    }

    private async Task SendQueuedAsync(IJSObjectReference link)
    {
        try
        {
            while (await _outgoing.Reader.WaitToReadAsync())
            {
                while (_outgoing.Reader.TryRead(out byte[]? packet))
                {
                    await link.InvokeVoidAsync("send", packet);
                }
            }
            await link.InvokeVoidAsync("close");
            await link.DisposeAsync();
        }
        catch (Exception exception) when (exception is JSException or JSDisconnectedException)
        {
            _connected = false;
            _status(new LinkStatus(LinkState.Failed, "The connection to the other player was lost."));
        }
        finally
        {
            _self.Dispose();
        }
    }

    private async Task<string> CallAsync(string method, params object?[] arguments)
    {
        try
        {
            return await _link!.InvokeAsync<string>(method, arguments);
        }
        catch (JSException exception)
        {
            // The script's message for the player comes first, then its stack.
            throw new EmulatorHostException(exception.Message.Split('\n')[0], exception);
        }
    }
}
