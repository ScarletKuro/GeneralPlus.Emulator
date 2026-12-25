// SPDX-License-Identifier: GPL-2.0-or-later

namespace GeneralPlus.Devices.Profiles;

/// <summary>
/// An oscillator on the board that firmware checks for: its output toggles while every
/// stop pin is driven low, and stays low otherwise.
/// </summary>
public sealed record BlinkerProfile
{
    /// <summary>The pin that reads the oscillator.</summary>
    public required PinProfile Output { get; init; }

    /// <summary>The pins that stop it while high.</summary>
    public required PinProfile[] Stops { get; init; }

    /// <summary>Milliseconds between changes of the output.</summary>
    public required int HalfPeriod { get; init; }
}
