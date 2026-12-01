// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Hardware;

/// <summary>
/// Event scheduling between the CPU and the peripherals.
/// </summary>
/// <remarks>
/// Peripheral state changes only at discrete edges: timer and timebase
/// expiries, audio sample clocks, display blanking edges and RTC flag edges.
/// Between edges the CPU runs ahead, accumulating cycles that have not yet
/// been applied to the peripherals. Peripherals are brought up to date when
/// the CPU crosses the next edge, and before every peripheral register
/// access, so firmware observes exactly the same peripheral time as when
/// peripherals are advanced after every instruction. Interrupt lines change
/// only at edges or register writes, which keeps interrupt sampling exact.
/// </remarks>
public sealed partial class Gpl951xx
{
    // CPU cycles executed since peripherals were last synchronized, measured
    // at the clock frequency held in _cpuClockDenominator.
    private long _pendingCpuCycles;
    // CPU cycles after which pending time reaches the next scheduled edge.
    private long _cpuCycleBudget;
    // Set when firmware writes a clock register; the new frequency applies
    // after the instruction that performed the write.
    private bool _cpuClockChanged;
    private bool _executingInstruction;

    /// <summary>Execute one instruction and bring peripherals up to the current time.</summary>
    public void StepInstruction()
    {
        if (Waiting || Sleeping)
        {
            AdvanceIdle(1000);
            return;
        }
        ExecuteInstruction();
        SynchronizePeripherals();
    }

    /// <summary>Advance peripherals by master ticks without executing instructions.</summary>
    public void Advance(ulong count)
    {
        SynchronizePeripherals();
        AdvancePeripherals(count);
        ScheduleNextEvent();
    }

    private void ExecuteInstruction()
    {
        uint pc = Cpu.ProgramCounter;
        if (BootMode == BootMode.Independent && pc >= 0x8000 && pc < 0x9000
            && _memory.AsSpan(0x8000, 4096).IndexOfAnyExcept((ushort)0) < 0)
        {
            throw new NotSupportedException($"Independent BIOS has no runtime service at word address {pc:x4}. "
                + "Use the reference ROM mode for software that requires vendor BIOS services.");
        }
        Instructions++;
        if (pc >= 0x9000)
        {
            RomInstructions++;
        }

        // Read the result first: register accesses during the instruction
        // synchronize peripherals and reset the pending count.
        int cycles;
        _executingInstruction = true;
        try
        {
            cycles = Cpu.Step(sampleInterrupts: false);
        }
        finally
        {
            _executingInstruction = false;
        }
        _pendingCpuCycles += cycles;
        if (_cpuClockChanged)
        {
            ApplyCpuClockChange();
        }
        // Peripherals see the elapsed instruction before the CPU samples IRQs,
        // so a timer expiring during the instruction is taken immediately.
        if (_pendingCpuCycles >= _cpuCycleBudget)
        {
            SynchronizePeripherals();
        }
        int entry = Cpu.SampleInterrupts();
        if (entry != 0)
        {
            Waiting = false;
            _pendingCpuCycles += entry;
            if (_pendingCpuCycles >= _cpuCycleBudget)
            {
                SynchronizePeripherals();
            }
        }
    }

    /// <summary>Apply pending CPU time to the peripherals.</summary>
    private void SynchronizePeripherals()
    {
        if (_pendingCpuCycles == 0)
        {
            return;
        }
        ulong ticks = ConvertCpuCycles((ulong)_pendingCpuCycles);
        _pendingCpuCycles = 0;
        AdvancePeripherals(ticks);
        ScheduleNextEvent();
    }

    /// <summary>
    /// A CPU clock write by an instruction takes effect after that instruction;
    /// a write from outside instruction execution takes effect immediately.
    /// </summary>
    private void OnCpuClockWritten()
    {
        if (_executingInstruction)
        {
            _cpuClockChanged = true;
        }
        else
        {
            ApplyCpuClockChange();
        }
    }

    private void ApplyCpuClockChange()
    {
        _cpuClockChanged = false;
        // Cycles of the writing instruction still run at the previous clock.
        SynchronizePeripherals();
        SetCpuClockFrequency(CpuClockHz);
        ScheduleNextEvent();
    }

    /// <summary>Recompute the CPU cycle budget until the next peripheral edge.</summary>
    private void ScheduleNextEvent()
    {
        _cpuCycleBudget = (long)CpuCyclesUntil(TicksUntilNextEvent()) - _pendingCpuCycles;
    }

    /// <summary>Master ticks until the earliest edge at which peripheral state can change.</summary>
    internal ulong TicksUntilNextEvent()
    {
        // Edge sources report ulong.MaxValue when idle. Work in relative ticks
        // and bound the horizon so tick-to-cycle conversion cannot overflow.
        ulong ticks = TimebaseHz;
        if (_nextFrame > Cycles)
        {
            ticks = Math.Min(ticks, _nextFrame - Cycles);
        }
        ticks = Math.Min(ticks, _nextSample - Cycles);
        ticks = Math.Min(ticks, NextDisplayEdge() - Cycles);
        ticks = Math.Min(ticks, TicksUntilTimerEdge());
        ticks = Math.Min(ticks, TicksUntilTimebaseEdge());
        ticks = Math.Min(ticks, Rtc.CyclesUntilFlagEdge());
        return Math.Max(ticks, 1);
    }

    /// <summary>
    /// Advance peripherals by master ticks. Callers keep each call within one
    /// peripheral edge, so the fixed subsystem order matches time order.
    /// </summary>
    private void AdvancePeripherals(ulong count)
    {
        if (count == 0)
        {
            return;
        }
        ulong previous = Cycles;
        Cycles = unchecked(Cycles + count);
        AdvanceDisplayTiming(previous);
        if (Rtc.AdvanceCycles(count, Sleeping))
        {
            Wake();
        }

        AdvanceTimers(count);
        AdvanceTimebases(count);
        while (Cycles >= _nextSample)
        {
            SampleInputs?.Invoke(_nextSample);
            _sound.Tick();
            int left = _dac[0] + _sound.LeftSample;
            int right = _dac[1] + _sound.RightSample;
            Audio.Add((short)Math.Clamp(left, short.MinValue, short.MaxValue));
            Audio.Add((short)Math.Clamp(right, short.MinValue, short.MaxValue));
            _nextSample = unchecked(_nextSample + 1000);
        }

        UpdateInterrupts();
    }

    private static ulong DivideUp(ulong value, ulong divisor)
    {
        return value / divisor + (value % divisor == 0 ? 0UL : 1UL);
    }
}
