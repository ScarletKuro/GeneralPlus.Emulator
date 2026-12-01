// SPDX-License-Identifier: GPL-2.0-or-later
// GPL95101UA datasheet section 5.3 and GPL951_Body.h clock-control definitions.
namespace GeneralPlus.Core.Hardware;

public sealed partial class Gpl951xx
{
    // Sub-tick remainder of CPU time, in units of 1/_cpuClockDenominator
    // master ticks. The denominator is the CPU frequency that pending cycles
    // are measured at.
    private ulong _cpuClockRemainder;
    private ulong _cpuClockDenominator = 8_000_000;

    /// <summary>The selected clock source before SYSCLK division.</summary>
    public ulong ClockSourceHz
    {
        get
        {
            ushort control = _memory[0x7807];
            if ((control & 0x4000) != 0)
            {
                return 32768;
            }
            // The documented enable selects the fast PLL source. Fine PLL
            // frequency selection/settling is not inferred from other SoCs.
            return (control & 0x8008) == 0x8008 ? 96_000_000UL : 8_000_000UL;
        }
    }

    public ulong SystemClockHz => ClockSourceHz >> (_memory[0x7807] & 7);
    public ulong CpuClockHz => SystemClockHz;

    /// <summary>Convert CPU cycles at the current CPU clock to elapsed master ticks.</summary>
    private ulong ConvertCpuCycles(ulong cycles)
    {
        ulong elapsed = checked(cycles * TimebaseHz + _cpuClockRemainder);
        _cpuClockRemainder = elapsed % _cpuClockDenominator;
        return elapsed / _cpuClockDenominator;
    }

    /// <summary>The fewest CPU cycles whose conversion reaches at least the given master ticks.</summary>
    private ulong CpuCyclesUntil(ulong ticks)
    {
        ulong required = checked(ticks * _cpuClockDenominator);
        if (required <= _cpuClockRemainder)
        {
            return 0;
        }
        return DivideUp(required - _cpuClockRemainder, TimebaseHz);
    }

    /// <summary>Change the CPU clock, keeping the fractional tick position.</summary>
    private void SetCpuClockFrequency(ulong frequency)
    {
        if (_cpuClockDenominator == frequency)
        {
            return;
        }
        _cpuClockRemainder = _cpuClockRemainder * frequency / _cpuClockDenominator;
        _cpuClockDenominator = frequency;
    }

    private bool ValidClockState()
    {
        bool denominatorValid = false;
        foreach (ulong source in new ulong[] { 8_000_000, 96_000_000, 32768 })
        {
            for (int divider = 0; divider < 8; divider++)
            {
                denominatorValid |= _cpuClockDenominator == source >> divider;
            }
        }
        if (!denominatorValid || _cpuClockRemainder >= _cpuClockDenominator)
        {
            return false;
        }
        // A phase may exceed its timer's current period when firmware has just
        // shortened the period; the overflow is pending. Bound phases by the
        // longest possible period so corrupt state cannot stall overflow loops.
        const ulong longestTimerPeriod = 65536UL * TimebaseHz * 256;
        if (_timerPhases.Any(phase => phase >= longestTimerPeriod))
        {
            return false;
        }
        return _timebasePhases.All(phase => phase < TimebaseHz);
    }
}
