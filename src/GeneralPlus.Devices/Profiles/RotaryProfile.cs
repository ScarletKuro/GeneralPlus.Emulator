// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>GPIO contacts and timing for a quadrature encoder.</summary>
public sealed class RotaryProfile
{
    /// <summary>The encoder's two GPIO contacts, least significant phase bit first.</summary>
    public InputSignal[] Pins { get; init; } = [];
    /// <summary>Encoder edges per second of emulated time while turning, 1–48000; defaults to 120.</summary>
    public int TransitionsPerSecond { get; init; } = 120;
    /// <summary>Encoder edges per full turn of the on-screen handle, 4–48000; defaults to 48.</summary>
    public int TransitionsPerRevolution { get; init; } = 48;
    /// <summary>Optional travel limit in encoder steps; null allows continuous rotation.</summary>
    public int? MaximumPosition { get; init; }
    /// <summary>Frames to wait after resetting the encoder, allowing accessory contacts to settle.</summary>
    public int EntryFrames { get; init; }
    /// <summary>Four pin patterns in the positive direction, starting at zero and changing one pin per step.</summary>
    public int[] Phases { get; init; } = [0, 1, 3, 2];
}
