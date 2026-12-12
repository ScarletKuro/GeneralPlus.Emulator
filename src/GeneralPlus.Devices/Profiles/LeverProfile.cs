// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>A spring-return lever with two held contacts and a neutral position.</summary>
public sealed class LeverProfile
{
    /// <summary>Contacts held while the lever is deflected left.</summary>
    public InputSignal[] Left { get; init; } = [];
    /// <summary>Contacts held while the lever is deflected right.</summary>
    public InputSignal[] Right { get; init; } = [];
    /// <summary>Caption for the left position.</summary>
    public string LeftLabel { get; init; } = "Left";
    /// <summary>Caption for the right position.</summary>
    public string RightLabel { get; init; } = "Right";
    /// <summary>Visual travel from the downward neutral position, in either direction.</summary>
    public int TravelDegrees { get; init; } = 35;
}
