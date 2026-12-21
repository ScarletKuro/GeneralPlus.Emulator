// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;

namespace GeneralPlus.Core.Chips.Gpl162;

public sealed partial class Gpl16238B : ICpuHost
{
    private const int ClockHz = 48_000_000;
    private const int FramePeriod = ClockHz / 60;

    /// <summary>Number of vertical blanks at the provisional 48 MHz / 60 Hz timing.</summary>
    public long VerticalBlanks { get; private set; }

    /// <summary>Executes one instruction and any peripheral edge it reaches.</summary>
    /// <returns>Elapsed CPU cycles.</returns>
    public int Step()
    {
        long before = Cpu.PendingCycles;
        Cpu.BeginExecution();
        try
        {
            Cpu.Run(this, observeLoops: false, maximumInstructions: 1);
        }
        finally
        {
            Cpu.EndExecution();
        }
        return (int)(Cpu.PendingCycles - before);
    }

    // PendingCycles is absolute time on this fixed-clock chip.
    private void ScheduleNextEdge()
    {
        long next = (VerticalBlanks + 1) * FramePeriod;
        long timer = CyclesUntilTimerEdge();
        if (timer != long.MaxValue)
        {
            next = Math.Min(next, _timerTime + timer);
        }
        Cpu.EventCycleBudget = next;
    }

    private void ProcessEdges()
    {
        AdvanceTimers();
        if (Cpu.PendingCycles >= (VerticalBlanks + 1) * FramePeriod)
        {
            VerticalBlanks++;
            _memory[VideoInterruptStatus] |= VerticalBlankFlags;
            Cpu.StopRequested = (VerticalBlanks & 1) == 0;
        }
        ReevaluateEdges();
    }

    private void ReevaluateEdges()
    {
        UpdateInterrupts();
        ScheduleNextEdge();
    }

    void ICpuHost.OnCycleBudgetReached() => ProcessEdges();

    void ICpuHost.OnInterruptEntered(int entryCycles)
    {
        if (Cpu.PendingCycles >= Cpu.EventCycleBudget)
        {
            ProcessEdges();
        }
    }

    void ICpuHost.OnClockChanged() => throw new NotSupportedException("The GPL16238B model runs at one fixed clock.");

    void ICpuHost.ObserveLoopInstruction(int cycles, int entryCycles, ulong romInstruction)
        => throw new NotSupportedException("The GPL16238B model does not observe loops.");

    void ICpuHost.OnEmptyBootRegion(uint address)
        => throw new NotSupportedException($"Execution reached the empty boot region at {address:x6}.");

    private static uint Interrupt(int line, bool asserted)
    {
        return asserted ? 1u << (UnspCpu.Irq0Line + line) : 0;
    }

    /// <summary>Drive IRQ4 (timers A-D), IRQ5 (video), IRQ6 (timebase C) and IRQ7 (timebases A and B).</summary>
    private void UpdateInterrupts()
    {
        bool timers = false;
        for (int timer = 0; timer < InterruptTimers; timer++)
        {
            timers |= Pending(TimerControl(timer));
        }
        const uint lines = 0xf0u << UnspCpu.Irq0Line;
        Cpu.SetInterruptLines(lines, Interrupt(4, timers)
            | Interrupt(5, (_memory[VideoInterruptEnable] & _memory[VideoInterruptStatus]) != 0)
            | Interrupt(6, Pending(TimebaseControl + 2))
            | Interrupt(7, Pending(TimebaseControl) || Pending(TimebaseControl + 1)));
    }

    /// <summary>Whether a timer or timebase has its flag (bit 15) and interrupt enable (bit 14) set.</summary>
    private bool Pending(uint control)
    {
        return (_memory[control] & 0xc000) == 0xc000;
    }
}
