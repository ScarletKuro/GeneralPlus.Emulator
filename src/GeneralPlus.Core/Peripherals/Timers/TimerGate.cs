// SPDX-License-Identifier: GPL-2.0-or-later
// Clock source B names from GPL951_Body.h and GPL95101UA datasheet section 5.9.
namespace GeneralPlus.Core.Peripherals.Timers;

/// <summary>
/// A timer's source B selection (control bits 6-4), which gates its source A: the timer
/// counts only while source B is high.
/// </summary>
/// <remarks>
/// The crystal selections are square waves, so they let half of a faster source through.
/// Firmware shows both cases with SYSCLK/256: a calibration against the crystal expects the
/// full rate with source B high, and main loops paced with the 2048 Hz selection keep their
/// documented times only at half of it. That the wave is low in the first half of its period
/// is assumed. The timebase and pin selections are not modelled and leave the gate open.
/// </remarks>
internal static class TimerGate
{
    /// <summary>The square wave that gates the timer; 0 while the gate stays open.</summary>
    public static ulong RateHz(ushort control)
    {
        return ((control >> 4) & 7) switch
        {
            0 => 2048,
            1 => 1024,
            2 => 256,
            _ => 0
        };
    }

    /// <summary>How many of the first <paramref name="ticks"/> of a clock of <paramref name="ticksPerSecond"/> the gate was open for.</summary>
    public static ulong OpenTicks(ulong rateHz, ulong ticks, ulong ticksPerSecond)
    {
        // In units of 1/rateHz ticks a period of the wave is ticksPerSecond long.
        ulong half = ticksPerSecond / 2;
        (ulong seconds, ulong rest) = Math.DivRem(ticks, ticksPerSecond);
        (ulong periods, ulong position) = Math.DivRem(rest * rateHz, ticksPerSecond);
        ulong open = (periods * half) + (position > half ? position - half : 0);
        return (seconds * half) + (open / rateHz);
    }

    /// <summary>The earliest time at which the gate has been open for <paramref name="openTicks"/>, the inverse of <see cref="OpenTicks"/>.</summary>
    public static ulong TimeOf(ulong rateHz, ulong openTicks, ulong ticksPerSecond)
    {
        if (openTicks == 0)
        {
            return 0;
        }
        ulong half = ticksPerSecond / 2;
        ulong seconds = (openTicks - 1) / half;
        ulong open = (openTicks - (seconds * half)) * rateHz;
        ulong periods = (open - 1) / half;
        ulong position = (periods * ticksPerSecond) + half + (open - (periods * half));
        return (seconds * ticksPerSecond) + ((position + rateHz - 1) / rateHz);
    }
}
