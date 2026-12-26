// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Interface.Components;

/// <summary>What the link dialog asks or shows.</summary>
internal enum LinkStep
{
    /// <summary>Whether the other player is nearby or somewhere else.</summary>
    Where,

    /// <summary>Whether this player invites or joins.</summary>
    Who,

    /// <summary>The invite code this player was sent.</summary>
    EnterInvite,

    /// <summary>This player's invite code, and the reply to it.</summary>
    SendInvite,

    /// <summary>This player's reply code.</summary>
    SendReply,

    /// <summary>The devices are looking for each other.</summary>
    Waiting,

    /// <summary>The devices are linked.</summary>
    Linked
}
