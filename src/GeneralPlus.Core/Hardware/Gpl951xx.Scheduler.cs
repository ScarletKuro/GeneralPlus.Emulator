// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Hardware;

/// <summary>
/// Event scheduling between the CPU and the peripherals.
/// </summary>
/// <remarks>
/// <para>
/// Peripheral register contents and interrupt lines change only at discrete
/// edges (timer and timebase expiries, audio sample clocks, display blanking
/// edges, RTC flag edges) and on register writes. The CPU runs ahead until it
/// crosses the next edge, accumulating cycles that have not yet been applied
/// as machine time.
/// </para>
/// <para>
/// Two levels of synchronization keep firmware-visible timing exact:
/// </para>
/// <list type="bullet">
/// <item>Machine time (<see cref="Cycles"/>) is brought up to date before
/// every peripheral register access, and any edge reached is processed.
/// Between edges this only converts pending cycles to master ticks.</item>
/// <item>Continuous peripheral state (timer phases, the RTC counter, display
/// phase) trails machine time and is caught up only when it is needed: at an
/// edge, before a register write, or before reading a timer counter. Until
/// the next edge it changes no register contents, so polled flags remain
/// exact while catch-up stays off the hot path.</item>
/// </list>
/// <para>
/// Firmware therefore observes the same peripheral time and interrupt timing
/// as when every peripheral is advanced after each instruction.
/// </para>
/// </remarks>
public sealed partial class Gpl951xx
{
    // CPU cycles executed but not yet converted to machine time, measured at
    // the clock frequency held in _cpuClockDenominator.
    private long _pendingCpuCycles;
    // CPU cycles, counted from the last time update, that reach the next edge.
    private long _cpuCycleBudget;
    // Machine time of the next edge, and the time continuous peripheral state
    // has been advanced to. No edge lies between _peripheralTime and Cycles.
    private ulong _nextEventTime;
    // Machine time of the next edge whose effects the CPU can observe.
    private ulong _nextVisibleEventTime;
    private ulong _peripheralTime;
    // Set when firmware writes a clock register; the new frequency applies
    // after the instruction that performed the write.
    private bool _cpuClockChanged;
    private bool _executingInstruction;
    // Independent boot without BIOS contents cannot service calls into the
    // boot region. The CPU cannot write that region, so this changes only on
    // reset or checkpoint restore.
    private bool _bootRegionEmpty;

    private void UpdateBootRegionState()
    {
        _bootRegionEmpty = BootMode == BootMode.Independent
            && _memory.AsSpan(0x8000, 4096).IndexOfAnyExcept((ushort)0) < 0;
    }

    /// <summary>Execute one instruction and bring peripherals up to the current time.</summary>
    public void StepInstruction()
    {
        if (Waiting || Sleeping)
        {
            AdvanceIdle(1000);
            return;
        }
        ExecuteInstruction(skipIdleLoops: false);
        SynchronizePeripherals();
    }

    /// <summary>Advance peripherals by master ticks without executing instructions.</summary>
    public void Advance(ulong count)
    {
        SynchronizePeripherals();
        AdvanceMachineTime(count);
        ScheduleNextEvent();
    }

    /// <param name="skipIdleLoops">Allow exact fast-forward of loops that wait for the next edge.</param>
    private void ExecuteInstruction(bool skipIdleLoops)
    {
        if (_bootRegionEmpty)
        {
            uint pc = Cpu.ProgramCounter;
            if (pc >= 0x8000 && pc < 0x9000)
            {
                throw new NotSupportedException($"Independent BIOS has no runtime service at word address {pc:x4}. "
                    + "Use the reference ROM mode for software that requires vendor BIOS services.");
            }
        }

        // Read the result first: register accesses during the instruction
        // update machine time and reset the pending count.
        // A faulting instruction leaves the machine unusable until Reset,
        // which clears this flag.
        _executingInstruction = true;
        int cycles = Cpu.Step(sampleInterrupts: false);
        _executingInstruction = false;
        _pendingCpuCycles += cycles;
        Instructions++;
        // Count instructions fetched at or above 0x9000 without a branch:
        // execution alternating between BIOS and game code would otherwise
        // mispredict on most instructions. Addresses are 22-bit, so the
        // subtraction sets bit 31 exactly when the address exceeds 0x8fff.
        ulong romInstruction = (0x8fffu - Cpu.InstructionAddress) >> 31;
        RomInstructions += romInstruction;
        if (_cpuClockChanged)
        {
            ApplyCpuClockChange();
        }
        // Peripherals see the elapsed instruction before the CPU samples IRQs,
        // so a timer expiring during the instruction is taken immediately.
        if (_pendingCpuCycles >= _cpuCycleBudget)
        {
            UpdateMachineTime();
        }
        int entry = Cpu.SampleInterrupts();
        if (entry != 0)
        {
            Waiting = false;
            _pendingCpuCycles += entry;
            if (_pendingCpuCycles >= _cpuCycleBudget)
            {
                UpdateMachineTime();
            }
            // Acknowledgement can clear an interrupt line; level-sensitive
            // sources whose flags are still pending reassert it.
            UpdateInterrupts();
        }
        if (skipIdleLoops)
        {
            if (_loopRecording)
            {
                RecordLoopInstruction(cycles, entry, romInstruction);
            }
            if (Cpu.BackwardBranchTaken && entry == 0)
            {
                OnBackwardBranch();
            }
        }
    }

    /// <summary>
    /// Convert pending CPU cycles to machine time, processing any edge that
    /// is reached. Register contents are current afterwards.
    /// </summary>
    private void UpdateMachineTime()
    {
        if (_pendingCpuCycles == 0)
        {
            return;
        }
        // Tick conversion carries its remainder exactly, so the cycles still
        // needed to reach the next edge are the budget minus those consumed.
        _cpuCycleBudget -= _pendingCpuCycles;
        Cycles += ConvertCpuCycles((ulong)_pendingCpuCycles);
        _pendingCpuCycles = 0;
        if (Cycles >= _nextEventTime)
        {
            CatchUpPeripherals();
            ScheduleNextEvent();
        }
    }

    /// <summary>Bring machine time and all continuous peripheral state up to date.</summary>
    private void SynchronizePeripherals()
    {
        UpdateMachineTime();
        CatchUpPeripherals();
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
        CancelLoopRecording();
        // Cycles of the writing instruction still run at the previous clock.
        SynchronizePeripherals();
        SetCpuClockFrequency(CpuClockHz);
        ScheduleNextEvent();
    }

    /// <summary>Find the next edge and the CPU cycle budget that reaches it.</summary>
    /// <remarks>Requires caught-up peripheral state.</remarks>
    private void ScheduleNextEvent()
    {
        ulong visible = TicksUntilNextVisibleEvent();
        ulong ticks = Math.Min(visible, TicksUntilNextSample());
        _nextEventTime = Cycles + ticks;
        _nextVisibleEventTime = Cycles + visible;
        _cpuCycleBudget = (long)CpuCyclesUntil(ticks) - _pendingCpuCycles;
    }

    /// <summary>Master ticks until the earliest edge at which peripheral state can change.</summary>
    internal ulong TicksUntilNextEvent()
    {
        return Math.Min(TicksUntilNextVisibleEvent(), TicksUntilNextSample());
    }

    /// <summary>
    /// Master ticks until the next edge the CPU can observe. Audio sample ticks
    /// change only sound state, which firmware reads through sound registers,
    /// unless a host input callback runs on them.
    /// </summary>
    private ulong TicksUntilNextVisibleEvent()
    {
        // Edge sources report ulong.MaxValue when idle. Work in relative ticks
        // and bound the horizon so tick-to-cycle conversion cannot overflow.
        ulong ticks = TimebaseHz;
        if (_nextFrame > Cycles)
        {
            ticks = Math.Min(ticks, _nextFrame - Cycles);
        }
        if (SampleInputs is not null)
        {
            ticks = Math.Min(ticks, TicksUntilNextSample());
        }
        ticks = Math.Min(ticks, NextDisplayEdge() - Cycles);
        ticks = Math.Min(ticks, TicksUntilTimerEdge());
        ticks = Math.Min(ticks, TicksUntilTimebaseEdge());
        ticks = Math.Min(ticks, Rtc.CyclesUntilFlagEdge());
        return Math.Max(ticks, 1);
    }

    private ulong TicksUntilNextSample()
    {
        return _nextSample - Cycles;
    }

    /// <summary>Advance machine time without executing instructions; peripherals follow immediately.</summary>
    private void AdvanceMachineTime(ulong count)
    {
        Cycles = unchecked(Cycles + count);
        CatchUpPeripherals();
    }

    /// <summary>
    /// Advance continuous peripheral state to machine time. Callers keep each
    /// catch-up within one peripheral edge, so the fixed subsystem order
    /// matches time order.
    /// </summary>
    private void CatchUpPeripherals()
    {
        if (_peripheralTime == Cycles)
        {
            return;
        }
        ulong previous = _peripheralTime;
        ulong count = unchecked(Cycles - previous);
        _peripheralTime = Cycles;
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
