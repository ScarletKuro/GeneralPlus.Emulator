// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;

namespace GeneralPlus.Core.Chips.Gpl162;

public sealed partial class Gpl162xx : ICpuHost
{
    // Firmware selects 96 MHz (0x7817 = 32 x 3 MHz); its 38 kHz infrared carrier
    // reloads a timer every 632 half-clocks, which only that rate produces.
    private const int ClockHz = 96_000_000;
    private const int FramePeriod = ClockHz / 60;

    /// <summary>Number of vertical blanks at the provisional 60 Hz timing.</summary>
    public long VerticalBlanks { get; private set; }

    // Stepping completed a frame, whose samples stay readable until the next step.
    private bool _steppedFrame;

    /// <inheritdoc/>
    public void StepInstruction()
    {
        if (_steppedFrame)
        {
            Audio.Clear();
            _steppedFrame = false;
        }
        ulong frame = Frames;
        SettleExternalInterrupt();
        Cpu.BeginExecution();
        try
        {
            if (Waiting || Sleeping)
            {
                AdvanceStopped();
            }
            else
            {
                Cpu.Run(this, observeLoops: false, maximumInstructions: 1);
            }
        }
        finally
        {
            Cpu.EndExecution();
        }
        if (Frames != frame)
        {
            _horizontalBlank.CompletePicture();
            Render();
            _steppedFrame = true;
        }
    }

    // PendingCycles is absolute time on this fixed-clock chip.
    private void ScheduleNextEdge()
    {
        long next = (VerticalBlanks + 1) * FramePeriod;
        if (Sleeping)
        {
            Cpu.EventCycleBudget = next;
            return;
        }
        long timer = CyclesUntilTimerEdge();
        if (timer != long.MaxValue)
        {
            next = Math.Min(next, _timerTime + timer);
        }
        next = Math.Min(next, NextHorizontalBlank());
        next = Math.Min(next, NextPositionHit());
        next = Math.Min(next, NextBlankEnd());
        next = Math.Min(next, NextCachedLineCheck());
        Cpu.EventCycleBudget = Math.Min(next, NextSoundEdge());
    }

    private void AdvancePeripherals()
    {
        AdvanceHorizontalBlank();
        if (Sleeping)
        {
            AdvanceAsleep();
            return;
        }
        AdvanceCachedLine();
        AdvanceBlank();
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
            if (!Sleeping)
            {
                RaiseBlank();
            }
            bool frameEnds = (VerticalBlanks & 1) == 0;
            if (!frameEnds)
            {
                // Only the second field is shown.
                _horizontalBlank.DiscardPicture();
            }
            Cpu.StopRequested |= frameEnds;
        }
        ReevaluateEdges();
    }

    private void ReevaluateEdges()
    {
        UpdateInterrupts();
        ScheduleNextEdge();
    }

    void ICpuHost.OnCycleBudgetReached() => ProcessEdges();

    void ICpuHost.OnInterruptEntered(int entryCycles) => EnterInterrupt();

    void ICpuHost.OnClockChanged() => throw new NotSupportedException("The GPL162xx model runs at one fixed clock.");

    void ICpuHost.ObserveLoopInstruction(int cycles, int entryCycles, ulong romInstruction)
        => _loops.OnInstruction(cycles, entryCycles, romInstruction);

    void ICpuHost.OnEmptyBootRegion(uint address)
    {
        if (_services is null)
        {
            throw new NotSupportedException($"Execution reached the empty boot region at {address:x6}.");
        }
        if (_services.Call(address))
        {
            _loops.NoteHiddenEffect();
        }
    }
}
