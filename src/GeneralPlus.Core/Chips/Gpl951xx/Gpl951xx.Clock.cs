// SPDX-License-Identifier: GPL-2.0-or-later
// GPL95101UA datasheet section 5.3 and GPL951_Body.h clock-control definitions.
namespace GeneralPlus.Core.Chips.Gpl951xx;

public sealed partial class Gpl951xx
{
    // Sub-tick remainder of CPU time, in units of 1/_cpuClockDenominator
    // master ticks. The denominator is the CPU frequency that pending cycles
    // are measured at.
    private ulong _cpuClockRemainder;
    private ulong _cpuClockDenominator = 8_000_000;

    // P_PLL_Sel reset value. Not documented for this chip; the nominal
    // "96 MHz PLL" configuration (24 x 4 MHz) is assumed. Every observed
    // firmware writes the selection before enabling the fast PLL.
    private const ushort PllSelectionResetValue = 0x0018;

    // P_BankSwitch reset value: bank 1, the flash window's base bank. Not documented;
    // firmware establishes it. Bank-switching helpers select bank = segment >> 5 (1 for
    // segments 0x20-0x3f, the window's first 2M words) and restore the value they found,
    // never writing it themselves, and one game's DAC interrupt decodes its next audio
    // block only while the register reads 1, so with any other reset value its music
    // would never play.
    private const ushort BankSwitchResetValue = 1;

    /// <summary>
    /// Fast PLL output selected by P_PLL_Sel (0x7817): the datasheet's
    /// 8-96 MHz range in 4 MHz steps, over the 5-bit C_PLL_Sel_Mask field.
    /// </summary>
    public ulong PllClockHz
    {
        get
        {
            // Selections outside 2..24 lie outside the documented range and
            // are held at its nearest bound.
            uint selection = _memory[0x7817] & 0x1fu;
            return Math.Clamp(selection, 2u, 24u) * 4_000_000UL;
        }
    }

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
            // C_PLL_Fast_En selects the fast PLL output, otherwise the internal
            // 8 MHz oscillator. C_CLK96M_En does not take part: firmware that
            // retunes the PLL to 48 MHz and the SPI flash clock with it, from
            // RAM, then clears it, which would make no sense were the CPU
            // falling back to 8 MHz. PLL lock time is not modeled.
            return (control & 0x8000) != 0 ? PllClockHz : 8_000_000UL;
        }
    }

    /// <summary>SYSCLK: the selected clock source divided by 2^n, where n is the low three bits of 0x7807.</summary>
    public ulong SystemClockHz => ClockSourceHz >> (_memory[0x7807] & 7);

    /// <summary>The frequency CPU cycles run at, equal to SYSCLK.</summary>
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
        IEnumerable<ulong> sources = Enumerable.Range(2, 23)
            .Select(selection => (ulong)selection * 4_000_000UL)
            .Append(8_000_000UL)
            .Append(32768UL);
        bool denominatorValid = sources.Any(source =>
            Enumerable.Range(0, 8).Any(divider => _cpuClockDenominator == source >> divider));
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
