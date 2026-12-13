// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>A movement detector reporting contact pulses.</summary>
public sealed class MotionContactProfile
{
    /// <summary>Contacts closed by movement.</summary>
    public InputSignal[] Signals { get; init; } = [];

    /// <summary>Maximum complete contact pulses per second of emulated time.</summary>
    public int PulsesPerSecond { get; init; } = 8;
}
