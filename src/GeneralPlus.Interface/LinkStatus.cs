// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Interface;

/// <summary>The device link's state and a line describing it.</summary>
/// <param name="State">Where the link stands.</param>
/// <param name="Message">A short description for the player.</param>
public sealed record LinkStatus(LinkState State, string Message)
{
    /// <summary>The status of a host without device links.</summary>
    public static LinkStatus Unavailable { get; } = new(LinkState.Unavailable, "Linking is not available here.");

    /// <summary>The status with no link open.</summary>
    public static LinkStatus Off { get; } = new(LinkState.Off, "Not linked.");
}
