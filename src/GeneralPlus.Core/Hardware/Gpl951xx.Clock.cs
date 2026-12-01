// SPDX-License-Identifier: GPL-2.0-or-later
// GPL95101UA datasheet section 5.3 and GPL951_Body.h clock-control definitions.
namespace GeneralPlus.Core.Hardware;

public sealed partial class Gpl951xx
{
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

    /// <summary>Execute one instruction, advancing peripherals on the fixed master timebase.</summary>
    public void StepInstruction()
    {
        if (Waiting)
        {
            AdvanceWaiting(1000);
            return;
        }
        if (Sleeping)
        {
            Advance(1000);
            return;
        }
        uint pc = Cpu.ProgramCounter;
        if (BootMode == BootMode.Independent && pc >= 0x8000 && pc < 0x9000
            && _memory.AsSpan(0x8000, 4096).IndexOfAnyExcept((ushort)0) < 0)
        {
            throw new NotSupportedException($"Independent BIOS has no runtime service at word address {pc:x4}. "
                + "Use the reference ROM mode for software that requires vendor BIOS services.");
        }
        // A clock write takes effect after the instruction that performs it.
        ulong frequency = CpuClockHz;
        Instructions++;
        if (pc >= 0x9000)
        {
            RomInstructions++;
        }
        int cycles = Cpu.Step(sampleInterrupts: false);
        AdvanceCpuCycles(cycles, frequency);
        // Peripherals see the elapsed instruction before the CPU samples IRQs.
        // A timer expiring in that instruction must not wait for another one.
        int entry = Cpu.SampleInterrupts();
        if (entry != 0)
        {
            Waiting = false;
            AdvanceCpuCycles(entry, CpuClockHz);
        }
    }

    private void AdvanceCpuCycles(int cycles, ulong frequency)
    {
        if (_cpuClockDenominator != frequency)
        {
            _cpuClockRemainder = _cpuClockRemainder * frequency / _cpuClockDenominator;
            _cpuClockDenominator = frequency;
        }
        ulong elapsed = checked((ulong)cycles * TimebaseHz + _cpuClockRemainder);
        _cpuClockRemainder = elapsed % frequency;
        Advance(elapsed / frequency);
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
        for (int timer = 0; timer < _timerPhases.Length; timer++)
        {
            ulong period = (65536UL - _memory[TimerPreload(timer)]) * TimebaseHz * TimerDivider(timer);
            if (_timerPhases[timer] >= period)
            {
                return false;
            }
        }
        return _timebasePhases.All(phase => phase < TimebaseHz);
    }
}
