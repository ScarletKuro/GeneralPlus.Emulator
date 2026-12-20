// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Chips.Gpl951xx;

/// <summary>
/// A timer's capture/compare output in PWM mode, as last configured: the
/// square wave a board can route to a pin, such as a speaker.
/// </summary>
/// <param name="Timer">Timer A–D as 0–3.</param>
/// <param name="Time">Master tick of the configuration change.</param>
/// <param name="Enabled">Whether the timer runs with its CCP unit in PWM mode.</param>
/// <param name="CountHz">Counting rate after the source divider; 0 for external or chained sources.</param>
/// <param name="Period">Counts per PWM cycle: 65536 minus the preload.</param>
/// <param name="Duty">The duty register as written.</param>
public readonly record struct PwmOutput(int Timer, ulong Time, bool Enabled, ulong CountHz, uint Period, ushort Duty)
{
    /// <summary>The square wave's frequency in hertz, or zero while disabled or externally clocked.</summary>
    public double FrequencyHz => Enabled && CountHz != 0 ? (double)CountHz / Period : 0;
}
