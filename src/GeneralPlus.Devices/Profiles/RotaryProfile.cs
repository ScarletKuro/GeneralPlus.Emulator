// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>GPIO contacts and timing for a quadrature encoder.</summary>
public sealed class RotaryProfile
{
    /// <summary>The encoder's two GPIO contacts, least significant phase bit first.</summary>
    public InputSignal[] Pins { get; init; } = [];
    /// <summary>Encoder edges per second of emulated time while turning, 1–48000; defaults to 120.</summary>
    public int TransitionsPerSecond { get; init; } = 120;
    /// <summary>
    /// Encoder edges from one resting place to the next, 1–64. A handle clicks from one to the
    /// next and never stops between them; 1, the default, lets it rest anywhere.
    /// </summary>
    public int TransitionsPerDetent { get; init; } = 1;
    /// <summary>Resting places in a full turn of the on-screen handle, 2–60; defaults to 12.</summary>
    public int DetentsPerRevolution { get; init; } = 12;
    /// <summary>Clicks per second of emulated time while a turning key is held, 1–30; defaults to 4.</summary>
    public int DetentsPerSecond { get; init; } = 4;
    /// <summary>Optional travel limit in encoder steps; null allows continuous rotation.</summary>
    public int? MaximumPosition { get; init; }
    /// <summary>Frames to wait after resetting the encoder, allowing accessory contacts to settle.</summary>
    public int EntryFrames { get; init; }
    /// <summary>Four pin patterns in the positive direction, starting at zero and changing one pin per step.</summary>
    public int[] Phases { get; init; } = [0, 1, 3, 2];
}
