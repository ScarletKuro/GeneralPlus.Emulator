// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;

namespace GeneralPlus.Core.Chips.Gpl162;

public sealed partial class Gpl16238B : ICpuHost
{
    // Firmware selects 96 MHz (0x7817 = 32 x 3 MHz); its 38 kHz infrared carrier
    // reloads a timer every 632 half-clocks, which only that rate produces.
    private const int ClockHz = 96_000_000;
    private const int FramePeriod = ClockHz / 60;

    /// <summary>Number of vertical blanks at the provisional 60 Hz timing.</summary>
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
        Cpu.EventCycleBudget = Math.Min(next, NextSoundEdge());
    }

    private void AdvancePeripherals()
    {
        AdvanceTimers();
        AdvanceSound();
        SampleExternalInterrupt();
    }

    private void ProcessEdges()
    {
        AdvancePeripherals();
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
}
