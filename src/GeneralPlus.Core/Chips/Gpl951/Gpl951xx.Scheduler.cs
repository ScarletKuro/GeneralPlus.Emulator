// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;

namespace GeneralPlus.Core.Chips.Gpl951;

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
public sealed partial class Gpl951xx : ICpuHost
{
    private bool _debugFrameCompleted;
    // Machine time of the next edge, and the time continuous peripheral state
    // has been advanced to. No edge lies between _peripheralTime and Cycles.
    // Pending CPU cycles and the cycle budget to the next edge live on the
    // CPU (UnspCpu.PendingCycles, UnspCpu.EventCycleBudget), where the
    // instruction loop counts them.
    private ulong _nextEventTime;
    // Machine time of the next edge whose effects the CPU can observe.
    private ulong _nextVisibleEventTime;
    private ulong _peripheralTime;

    /// <summary>
    /// Independent boot without BIOS contents cannot service calls into the
    /// boot region. The CPU cannot write that region, so this changes only on
    /// reset or checkpoint restore.
    /// </summary>
    private void UpdateBootRegionState()
    {
        Cpu.TrapEmptyBootRegion = BootMode == BootMode.Independent
            && _memory.AsSpan(0x8000, 4096).IndexOfAnyExcept((ushort)0) < 0;
    }

    /// <summary>Execute one instruction and bring peripherals up to the current time.</summary>
    public void StepInstruction()
    {
        if (_debugFrameCompleted)
        {
            Audio.Clear();
            _debugFrameCompleted = false;
        }
        Cpu.BeginExecution();
        try
        {
            if (Waiting || Sleeping)
            {
                AdvanceIdle(Math.Min(1000, _nextFrame - Cycles));
            }
            else
            {
                Cpu.Run(this, observeLoops: false, maximumInstructions: 1);
                SynchronizePeripherals();
            }
        }
        finally
        {
            Cpu.EndExecution();
        }
        if (Cycles >= _nextFrame)
        {
            CompleteFrame();
            _debugFrameCompleted = true;
        }
    }

    /// <summary>Advance peripherals by master ticks without executing instructions.</summary>
    public void Advance(ulong count)
    {
        SynchronizePeripherals();
        AdvanceMachineTime(count);
        ScheduleNextEvent();
    }

    void ICpuHost.OnCycleBudgetReached()
    {
        UpdateMachineTime();
    }

    void ICpuHost.OnClockChanged()
    {
        ApplyCpuClockChange();
    }

    void ICpuHost.OnInterruptEntered(int entryCycles)
    {
        Waiting = false;
        if (Cpu.PendingCycles >= Cpu.EventCycleBudget)
        {
            UpdateMachineTime();
        }
        // Acknowledgement can clear an interrupt line; level-sensitive
        // sources whose flags are still pending reassert it.
        UpdateInterrupts();
    }

    void ICpuHost.ObserveLoopInstruction(int cycles, int entryCycles, ulong romInstruction)
    {
        _loops.OnInstruction(cycles, entryCycles, romInstruction);
    }

    void ICpuHost.OnEmptyBootRegion(uint address)
    {
        throw new NotSupportedException($"Independent BIOS has no runtime service at word address {address:x4}. "
            + "Use the reference ROM mode for software that requires vendor BIOS services.");
    }
    /// <summary>
    /// Convert pending CPU cycles to machine time, processing any edge that
    /// is reached. Register contents are current afterwards.
    /// </summary>
    private void UpdateMachineTime()
    {
        if (Cpu.PendingCycles == 0)
        {
            return;
        }
        // Tick conversion carries its remainder exactly, so the cycles still
        // needed to reach the next edge are the budget minus those consumed.
        Cpu.EventCycleBudget -= Cpu.PendingCycles;
        Cycles += ConvertCpuCycles((ulong)Cpu.PendingCycles);
        Cpu.PendingCycles = 0;
        if (Cycles >= _nextFrame)
        {
            // The frame boundary ends the run after the current instruction.
            Cpu.StopRequested = true;
        }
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
        if (Cpu.ExecutingInstruction)
        {
            Cpu.ClockChangePending = true;
        }
        else
        {
            ApplyCpuClockChange();
        }
    }

    private void ApplyCpuClockChange()
    {
        Cpu.ClockChangePending = false;
        _loops.Cancel();
        // Cycles of the writing instruction still run at the previous clock.
        SynchronizePeripherals();
        SetCpuClockFrequency(CpuClockHz);
        ScheduleNextEvent();
        // PWM frequencies follow SYSCLK.
        for (int timer = 0; timer < 4; timer++)
        {
            ReportPwmOutput(timer);
        }
    }

    /// <summary>Find the next edge and the CPU cycle budget that reaches it.</summary>
    /// <remarks>Requires caught-up peripheral state.</remarks>
    private void ScheduleNextEvent()
    {
        ulong visible = TicksUntilNextVisibleEvent();
        ulong ticks = Math.Min(visible, TicksUntilNextSample());
        _nextEventTime = Cycles + ticks;
        _nextVisibleEventTime = Cycles + visible;
        Cpu.EventCycleBudget = (long)CpuCyclesUntil(ticks) - Cpu.PendingCycles;
    }

    /// <summary>
    /// Master ticks until the next edge the CPU can observe. Audio sample ticks
    /// change only sound state, which firmware reads through sound registers,
    /// unless a host input callback may change something on them.
    /// </summary>
    internal ulong TicksUntilNextVisibleEvent()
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
            ticks = Math.Min(ticks, TicksUntilInputChange());
        }
        ticks = Math.Min(ticks, NextDisplayEdge() - Cycles);
        ticks = Math.Min(ticks, NextHorizontalBlank(Cycles) - Cycles);
        ticks = Math.Min(ticks, TicksUntilTimerEdge());
        ticks = Math.Min(ticks, TicksUntilTimebaseEdge());
        ticks = Math.Min(ticks, Rtc.CyclesUntilFlagEdge());
        ticks = Math.Min(ticks, TicksUntilTouchEdge());
        return Math.Max(ticks, 1);
    }

    internal ulong TicksUntilNextSample()
    {
        return _nextSample - Cycles;
    }

    /// <summary>Master ticks until the first sample tick on which the input callback may change something.</summary>
    private ulong TicksUntilInputChange()
    {
        ulong ticks = TicksUntilNextSample();
        if (_inputsRestUntil <= _nextSample)
        {
            return ticks;
        }
        // Callers look no further than a second ahead, which also keeps this from overflowing.
        ulong rest = Math.Min(_inputsRestUntil - _nextSample, TimebaseHz);
        return ticks + (DivideUp(rest, SampleTicks) * SampleTicks);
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
        AdvanceHorizontalBlank(previous);
        if (Rtc.AdvanceCycles(count, Sleeping))
        {
            Wake();
        }

        AdvanceTimers(count, Cycles, 0, FirstDacTimer - 1);
        AdvanceTimebases(count);
        AdvanceTouch(previous);
        // The DAC timers advance up to each audio sample in turn: an overflow
        // that only plays the next value is no edge, so a span can hold
        // several, and each sample must mix the value current at its time.
        ulong time = previous;
        while (Cycles >= _nextSample)
        {
            AdvanceTimers(unchecked(_nextSample - time), _nextSample, FirstDacTimer, 7);
            time = _nextSample;
            SampleInputs?.Invoke(_nextSample);
            Sound.Tick();
            int left = _dac[0] + Sound.LeftSample;
            int right = _dac[1] + Sound.RightSample;
            Audio.Add((short)Math.Clamp(left, short.MinValue, short.MaxValue));
            Audio.Add((short)Math.Clamp(right, short.MinValue, short.MaxValue));
            _soundRecorder?.EndSample(_dac[0], _dac[1], left, right);
            _nextSample = unchecked(_nextSample + SampleTicks);
        }
        AdvanceTimers(unchecked(Cycles - time), Cycles, FirstDacTimer, 7);

        UpdateInterrupts();
    }

    private static ulong DivideUp(ulong value, ulong divisor)
    {
        return (value / divisor) + (value % divisor == 0 ? 0UL : 1UL);
    }
}
