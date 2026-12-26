// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Hosting;
using Microsoft.JSInterop;

namespace GeneralPlus.Mobile;

internal sealed partial class AndroidEmulatorHost
{
    // Set from the interface; read by the emulation thread.
    private volatile BleLinkTransport? _linkTransport;
    private volatile InternetLinkTransport? _internetLink;
    private LinkStatus _linkStatus = LinkStatus.Off;
    // Counts the links closed; the interface's thread only.
    private int _closedLinks;


    public override LinkMethods LinkMethodsFor(LinkProfile link) => LinkMethods.Nearby | LinkMethods.Internet;

    /// <inheritdoc/>
    public override ITextSharing? TextSharing { get; } = new AndroidTextSharing();

    /// <summary>The interface's page, which holds links over the internet.</summary>
    public Func<Task<IJSRuntime>>? Page { get; set; }

    /// <inheritdoc/>
    public override async Task<string> InviteAsync() => await (await OpenInternetLinkAsync()).InviteAsync();

    /// <inheritdoc/>
    public override async Task<string> AnswerInviteAsync(string invite) => await (await OpenInternetLinkAsync()).AnswerAsync(invite);

    /// <inheritdoc/>
    public override Task AcceptReplyAsync(string reply)
    {
        return _internetLink?.AcceptAsync(reply) ?? throw new EmulatorHostException("This link has ended. Create a new invite.");
    }

    private async Task<InternetLinkTransport> OpenInternetLinkAsync()
    {
        CloseLink();
        int closed = _closedLinks;
        IJSRuntime page = await (Page ?? throw new EmulatorHostException("The page is not ready."))();
        InternetLinkTransport? opened = null;
        // A link that was replaced has nothing more to say.
        opened = await InternetLinkTransport.CreateAsync(page, status =>
        {
            if (opened is not null && opened == _internetLink)
            {
                ReportLink(status);
            }
        });
        if (closed != _closedLinks)
        {
            opened.Dispose();
            throw new EmulatorHostException("The link was cancelled.");
        }
        _internetLink = opened;
        return opened;
    }

    public override async Task<LinkStatus> LinkAsync(LinkMode mode)
    {
        CloseLink();
        if (mode == LinkMode.Disconnect)
        {
            ReportLink(LinkStatus.Off);
            return LinkStatus.Off;
        }
        await RequestBluetoothAsync();
        _linkTransport = BleLinkTransport.Start(Platform.AppContext, mode == LinkMode.Host, ReportLink);
        return _linkStatus;
    }

    private static async Task RequestBluetoothAsync()
    {
        // Android 12 grants scanning, connecting and advertising together; before
        // it, finding nearby devices needs location permission.
        PermissionStatus status = await MainThread.InvokeOnMainThreadAsync(() => OperatingSystem.IsAndroidVersionAtLeast(31)
            ? Permissions.RequestAsync<Permissions.Bluetooth>()
            : Permissions.RequestAsync<Permissions.LocationWhenInUse>());
        if (status != PermissionStatus.Granted)
        {
            throw new EmulatorHostException("Linking needs permission to use Bluetooth with nearby devices.");
        }
    }

    private void CloseLink()
    {
        _closedLinks++;
        BleLinkTransport? transport = _linkTransport;
        _linkTransport = null;
        transport?.Dispose();
        InternetLinkTransport? internetLink = _internetLink;
        _internetLink = null;
        internetLink?.Dispose();
    }

    private void ReportLink(LinkStatus status)
    {
        _linkStatus = status;
        Events?.OnLinkStatus(status);
    }

    protected override ILinkTransport? ConnectedLink => _linkTransport is { Connected: true } nearby ? nearby
        : _internetLink is { Connected: true } distant ? distant : null;

    /// <summary>Logs the link traffic, so a failing exchange can be diagnosed.</summary>
    protected override void OnLinkStatistics(LinkPortStatistics statistics)
    {
        BleLinkTransport.Log($"signals: {statistics.SentChanges} sent, {statistics.ReceivedChanges} received, "
            + $"{statistics.LateChanges} late (latest {statistics.LongestLateMilliseconds:F0} ms), {statistics.HeldFrames} frames held, waited {statistics.WaitedMilliseconds:F0} ms; "
            + _linkTransport?.TakeStatistics());
    }
}
