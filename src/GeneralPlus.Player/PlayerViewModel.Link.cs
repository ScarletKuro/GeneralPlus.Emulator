// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

// Linking the device with another player's.
internal sealed partial class PlayerViewModel
{
    private string? _linkError;
    private bool _linkOpen;

    /// <summary>Whether the link dialog is open.</summary>
    public bool LinkOpen => _linkOpen;

    /// <summary>Whether the open device can link with another.</summary>
    public bool HasLink => Client.CanLink;

    /// <summary>Whether another player is connected.</summary>
    public bool Linked => Client.Link.State == LinkState.Connected;

    /// <summary>Whether the devices are looking for each other.</summary>
    public bool Linking => Client.Link.State is LinkState.Hosting or LinkState.Searching;

    /// <summary>Whether the last link ended by itself.</summary>
    public bool LinkFailed => Client.Link.State == LinkState.Failed;

    /// <summary>Whether a link can be started.</summary>
    public bool CanStartLink => !Linked && !Linking;

    /// <summary>What the link dialog is about now.</summary>
    public string LinkTitle => Linked ? "Linked" : Linking ? "Linking" : "Who invites?";

    /// <summary>What the other player does while this one waits.</summary>
    public string LinkHint => Client.Link.State == LinkState.Hosting
        ? "On the other computer, open Link and choose Join a player."
        : "On the other computer, open Link and choose Invite a player.";

    /// <summary>What to do in the game once linked.</summary>
    public string LinkedAdvice => Client.LinkedAdvice;

    /// <summary>Where the link stands.</summary>
    public string LinkMessage => Client.Link.Message;

    /// <summary>Why the link could not be started, or why it ended.</summary>
    public string? LinkProblem => _linkError ?? (LinkFailed ? LinkMessage : null);

    /// <summary>Link with another player. The game runs on: both find their way to its own link meanwhile.</summary>
    public void ShowLink()
    {
        if (HasLink && !DialogOpen)
        {
            _linkError = null;
            _linkOpen = true;
            Refresh();
        }
    }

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
