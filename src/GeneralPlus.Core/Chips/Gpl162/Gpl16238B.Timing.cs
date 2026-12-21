// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;

namespace GeneralPlus.Core.Chips.Gpl162;

public sealed partial class Gpl16238B : ICpuHost
{
    private const int ClockHz = 48_000_000;
    private const int FramePeriod = ClockHz / 60;
    private const int CrystalHz = 32768;
    private long _lastTimerCycle;
    private long _timerBPhase;

    /// <summary>Number of frame boundaries at the provisional 48 MHz / 60 Hz timing.</summary>
    public long VerticalBlanks { get; private set; }

    /// <summary>Executes one instruction and advances timer B and the video interrupt clock.</summary>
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

    private bool TimerRunning => (_memory[0x78c8] & 0x200f) == 0x2002;
    private long TimerPeriod => (65536L - _memory[0x78ca]) * ClockHz;

    private void AdvanceTimer()
    {
        long elapsed = Cpu.PendingCycles - _lastTimerCycle;
        _lastTimerCycle = Cpu.PendingCycles;
        if (TimerRunning)
        {
            _timerBPhase += elapsed * CrystalHz;
            if (_timerBPhase >= TimerPeriod)
            {
                _timerBPhase %= TimerPeriod;
                _memory[0x78c8] |= 0x8000;
                UpdateTimerInterrupt();
            }
        }
    }

    // PendingCycles is absolute time on this fixed-clock chip. Carry the fractional
    // crystal phase across each deadline, including instructions spanning the edge.
    private void ScheduleNextEdge()
    {
        long next = (VerticalBlanks + 1) * FramePeriod;
        if (TimerRunning)
        {
            long until = (TimerPeriod - _timerBPhase + CrystalHz - 1) / CrystalHz;
            next = Math.Min(next, _lastTimerCycle + until);
        }
        Cpu.EventCycleBudget = next;
    }

    private void ProcessEdges()
    {
        AdvanceTimer();
        if (Cpu.PendingCycles >= (VerticalBlanks + 1) * FramePeriod)
        {
            VerticalBlanks++;
            _memory[0x7063] |= 1;
            UpdateVideoInterrupt();
            Cpu.StopRequested = (VerticalBlanks & 1) == 0;
        }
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

    void ICpuHost.OnClockChanged() => throw new NotSupportedException();
    void ICpuHost.ObserveLoopInstruction(int cycles, int entryCycles, ulong romInstruction) => throw new NotSupportedException();
    void ICpuHost.OnEmptyBootRegion(uint address) => throw new NotSupportedException();

    private void UpdateTimerInterrupt()
    {
        bool pending = (_memory[0x78c8] & 0xc000) == 0xc000;
        _memory[0x78a1] = (ushort)((_memory[0x78a1] & ~0x2000) | (pending ? 0x2000 : 0));
        Cpu.SetInterruptLine(UnspCpu.Irq0Line + 4, pending);
    }

    private void UpdateVideoInterrupt()
    {
        Cpu.SetInterruptLine(UnspCpu.Irq0Line + 5, (_memory[0x7062] & _memory[0x7063] & 1) != 0);
    }
}
