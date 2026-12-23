// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>
/// A device played both ways up. Turned over, its finger reaches a hard button
/// in a second hole instead of the soft pad, and buttons trade places.
/// </summary>
public sealed class FlipProfile
{
    /// <summary>Signals driven while the finger is in the second hole.</summary>
    public InputSignal[] Contact { get; init; } = [];
    /// <summary>Signals driven while the hard button is pressed.</summary>
    public InputSignal[] Press { get; init; } = [];
    /// <summary>The two buttons, one on each side of the device, that change places when it is turned over.</summary>
    public string[] Swap { get; init; } = [];
}
