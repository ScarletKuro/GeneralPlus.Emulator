// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>
/// A sound link between two devices: one device's speaker, driven by a timer's
/// PWM output, heard by the other's microphone ADC.
/// </summary>
public sealed class LinkProfile
{
    /// <summary>The timer, A–D, whose PWM output drives the speaker.</summary>
    public string Timer { get; init; } = "B";

    /// <summary>Peak microphone sample, 1–32767, of a received tone.</summary>
    public int Level { get; init; } = 12000;
}
