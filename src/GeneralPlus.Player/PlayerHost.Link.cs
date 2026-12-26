// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

// Links the device with another player's over the local network.
internal sealed partial class PlayerHost
{
    // Set from the interface; read by the emulation thread.
    private volatile NetworkLinkTransport? _link;
    private volatile LinkStatus _linkStatus = LinkStatus.Off;

    /// <inheritdoc/>
    public override LinkMethods LinkMethodsFor(LinkProfile link) => LinkMethods.Nearby;

    /// <inheritdoc/>
    protected override ILinkTransport? ConnectedLink => _link is { Connected: true } link ? link : null;

    /// <inheritdoc/>
    public override Task<LinkStatus> LinkAsync(LinkMode mode)
    {
        CloseLink();
        if (mode != LinkMode.Disconnect)
        {
            _link = NetworkLinkTransport.Start(mode == LinkMode.Host, ReportLink);
        }
        return Task.FromResult(_linkStatus);
    }

    /// <summary>Leave the link, if there is one.</summary>
    public void CloseLink()
    {
        _link?.Dispose();
        _link = null;
        ReportLink(LinkStatus.Off);
    }

    private void ReportLink(LinkStatus status)
    {
        _linkStatus = status;
        Events?.OnLinkStatus(status);
    }
}
