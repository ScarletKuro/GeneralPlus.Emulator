// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Hosting;

// Joins the running machine to another device over the host's transport.
public abstract partial class LocalEmulatorHost
{
    // Emulation thread only.
    private readonly MachineLink _link = new();
    private long _linkReported;

    /// <inheritdoc/>
    public virtual ITextSharing? TextSharing => null;

    /// <inheritdoc/>
    public virtual LinkMethods LinkMethodsFor(LinkProfile link) => LinkMethods.None;

    /// <summary>The transport while another device is connected, or null; read before each frame.</summary>
    protected virtual ILinkTransport? ConnectedLink => null;

    /// <inheritdoc/>
    public virtual Task<string> InviteAsync() => throw new EmulatorHostException(LinkStatus.Unavailable.Message);

    /// <inheritdoc/>
    public virtual Task<string> AnswerInviteAsync(string invite) => throw new EmulatorHostException(LinkStatus.Unavailable.Message);

    /// <inheritdoc/>
    public virtual Task AcceptReplyAsync(string reply) => throw new EmulatorHostException(LinkStatus.Unavailable.Message);

    /// <inheritdoc/>
    public virtual Task<LinkStatus> LinkAsync(LinkMode mode)
    {
        return Task.FromResult(LinkStatus.Unavailable);
    }

    /// <summary>The link traffic of the last few seconds, reported while linked.</summary>
    protected virtual void OnLinkStatistics(LinkPortStatistics statistics)
    {
    }

    private void ReportLinkStatistics()
    {
        if (_link.Port is not { } port || Stopwatch.GetElapsedTime(_linkReported) < TimeSpan.FromSeconds(5))
        {
            return;
        }
        _linkReported = Stopwatch.GetTimestamp();
        OnLinkStatistics(port.TakeStatistics());
    }
}
