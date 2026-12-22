// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

// Linking the device with another player's.
internal sealed partial class PlayerViewModel
{
    private string? _linkError;

    /// <summary>Whether the open device can link with another.</summary>
    public bool HasLink => Client.CanLink && Client.Controls?.Link is not null;

    /// <summary>Whether another player is connected.</summary>
    public bool Linked => Client.Link.State == LinkState.Connected;

    /// <summary>Whether a link can be started.</summary>
    public bool CanStartLink => Client.Link.State is LinkState.Off or LinkState.Failed;

    /// <summary>Whether there is a link, or a search for one, to end.</summary>
    public bool CanEndLink => !CanStartLink;

    /// <summary>Where the link stands.</summary>
    public string LinkMessage => Client.Link.Message;

    /// <summary>Why the link could not be started.</summary>
    public string? LinkError => _linkError;

    /// <summary>Wait for another player.</summary>
    public Task HostLinkAsync() => RunLinkAsync(LinkMode.Host);

    /// <summary>Look for a hosting player.</summary>
    public Task JoinLinkAsync() => RunLinkAsync(LinkMode.Join);

    /// <summary>Leave the link.</summary>
    public Task EndLinkAsync() => RunLinkAsync(LinkMode.Disconnect);

    private async Task RunLinkAsync(LinkMode mode)
    {
        _linkError = null;
        try
        {
            await Client.LinkAsync(mode);
        }
        catch (EmulatorHostException exception)
        {
            _linkError = exception.Message;
        }
        Refresh();
    }
}
