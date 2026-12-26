// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Hosting;

namespace GeneralPlus.Web.Emulation;

// Joins the running machine to another player's over the page's link.
internal sealed partial class WorkerEmulator
{
    private readonly MachineLink _link = new();
    private PageLinkTransport? _linkTransport;

    /// <summary>The page's link opened or ended.</summary>
    public void SetLinked(bool linked)
    {
        _linkTransport = linked ? new PageLinkTransport() : null;
    }

    /// <summary>The page passes on a packet from the other player.</summary>
    public void ReceiveLinkPacket(byte[] packet)
    {
        _linkTransport?.Receive(packet);
    }

    // Whether this frame is held because the other device is behind, so that both run at the
    // slower one's pace (see ILinkPort.AheadOfPeer).
    private bool WaitForLink(BrowserSession session)
    {
        // An infrared port would block the worker; see WebEmulatorHost.LinkMethodsFor.
        _link.Sync(session.Machine, session.Controls.Link is { Infrared: null } link ? link : null, _linkTransport);
        if (_link.Port is not { AheadOfPeer: true } port)
        {
            return false;
        }
        port.Poll();
        return true;
    }
}
