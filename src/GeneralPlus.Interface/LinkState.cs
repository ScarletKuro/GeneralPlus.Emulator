// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Interface;

/// <summary>Where the host's device link stands.</summary>
public enum LinkState
{
    /// <summary>This host cannot link devices.</summary>
    Unavailable,
    /// <summary>No link is open or being opened.</summary>
    Off,
    /// <summary>Waiting for another device to join.</summary>
    Hosting,
    /// <summary>Looking for a hosting device.</summary>
    Searching,
    /// <summary>Connected: the game can talk to the other device.</summary>
    Connected,
    /// <summary>The link could not open or was lost; see the message.</summary>
    Failed
}
