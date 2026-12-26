// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Hosting;

namespace GeneralPlus.Web.Emulation;

// Joins the running machine to another player's over the page's link.
internal sealed partial class WorkerEmulator
{
    private readonly MachineLink _link = new();
    private PageLinkTransport? _linkTransport;

    /// <summary>Whether the running game's link waits for packets inside a frame, which the page must prepare.</summary>
    public bool LinkWaits => _session?.Controls.Link?.Infrared is not null;

    /// <summary>The page's link opened, with or without a way to wait for its packets, or ended.</summary>
    public void SetLinked(bool linked, bool canWait)
    {
        _linkTransport = linked ? new PageLinkTransport(canWait) : null;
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
        // A link made for another game may not be able to wait, as an infrared port must.
        bool usable = session.Controls.Link?.Infrared is null || _linkTransport is { CanWait: true };
        _link.Sync(session.Machine, session.Controls.Link, usable ? _linkTransport : null);
        if (_link.Port is not { AheadOfPeer: true } port)
        {
            return false;
        }
        port.Poll();
        return true;
    }
}
