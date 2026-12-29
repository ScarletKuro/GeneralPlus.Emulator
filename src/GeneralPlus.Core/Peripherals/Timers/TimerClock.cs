// SPDX-License-Identifier: GPL-2.0-or-later
// Timebase rates derived from MAME generalplus_gpl_timebase.cpp, BSD-3-Clause, copyright David Haywood.
namespace GeneralPlus.Core.Peripherals.Timers;

/// <summary>
/// Clock selection of the timers and timebases GPL951xx and GPL162xx share.
/// Each chip owns its timers' registers, counts and interrupt routing.
/// </summary>
internal static class TimerClock
{
    /// <summary>The rate a timer's source A selection (control bits 3-0) counts at; 0 for sources not synthesized here.</summary>
    public static ulong SourceHz(ushort control, ulong systemClockHz)
    {
        return (control & 15) switch
        {
            0 or 1 => systemClockHz,
            2 => 32768,
            3 => 8192,
            4 => 4096,
            // Constant levels, the next timer and external pins.
            _ => 0
        };
    }

    /// <summary>Source clocks per timer count.</summary>
    public static ulong Divider(ushort control)
    {
        return (control & 15) switch
        {
            0 => 2,
            1 => 256,
            _ => 1
        };
    }

    /// <summary>
    /// The phase a timer starts at after <paramref name="ticks"/> of a clock of
    /// <paramref name="ticksPerSecond"/>: aligned to the edges of a crystal
    /// source (32768, 8192 or 4096 Hz), which is one divided clock shared by
    /// every timer, and 0 for system-clock sources.
    /// </summary>
    /// <remarks>
    /// Timers that count the same crystal source tick on the same edges
    /// however far apart they were enabled: firmware runs two 4096 Hz timers
    /// with one-count periods into one interrupt handler, which on hardware
    /// overflow together and take one interrupt per edge.
    /// </remarks>
    public static ulong EdgePhase(ushort control, ulong ticks, ulong ticksPerSecond)
    {
        ulong frequency = (control & 15) is 2 or 3 or 4 ? SourceHz(control, 0) : 0;
        return frequency == 0 ? 0 : (ulong)((UInt128)ticks * frequency % ticksPerSecond);
    }

    /// <summary>How often timebase A, B or C (0-2) sets its flag: 1 to 1024 Hz by control bits 1-0; 0 for the reserved selection.</summary>
    public static ulong TimebaseHz(int timebase, ushort control)
    {
        int which = (timebase * 4) + (control & 3);
        return which == 0 ? 0 : 1UL << (which - 1);
    }
}
