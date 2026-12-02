// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Hardware;

public sealed partial class Gpl951xx
{
    /// <summary>WAIT gates CPU execution while peripheral clocks continue running.</summary>
    public bool Waiting
    {
        get => _waiting;
        private set
        {
            _waiting = value;
            Cpu.StopRequested |= value;
        }
    }

    private bool _waiting;

    /// <summary>Advance time while the CPU is stopped by WAIT or HALT, by at most the given ticks.</summary>
    private void AdvanceIdle(ulong maximum)
    {
        CancelLoopRecording();
        SynchronizePeripherals();
        if (Sleeping)
        {
            AdvanceMachineTime(Math.Min(maximum, 1000));
        }
        else
        {
            AdvanceWaiting(maximum);
        }
        ScheduleNextEvent();
    }

    private void AdvanceWaiting(ulong maximum)
    {
        // A pending eligible interrupt may already exist when WAIT is written,
        // or a host GPIO may have asserted one between emulation calls.
        int entry = Cpu.SampleInterrupts(ignoreReturnDelay: true);
        if (entry == 0)
        {
            // Interrupt lines change only at peripheral edges, so the stopped
            // CPU can skip directly to the next one.
            AdvanceMachineTime(Math.Min(maximum, TicksUntilNextVisibleEvent()));
            entry = Cpu.SampleInterrupts(ignoreReturnDelay: true);
        }
        if (entry != 0)
        {
            Waiting = false;
            Cpu.PendingCycles += entry;
            SynchronizePeripherals();
        }
    }
}
