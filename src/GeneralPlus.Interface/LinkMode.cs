// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Interface;

/// <summary>What the player asks the host's device link to do.</summary>
public enum LinkMode
{
    /// <summary>Wait for another device to join this one.</summary>
    Host,
    /// <summary>Look for a hosting device and connect to it.</summary>
    Join,
    /// <summary>Close the link.</summary>
    Disconnect
}
