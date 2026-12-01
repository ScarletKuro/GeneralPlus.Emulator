// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Hardware;

public sealed partial class Gpl951xx
{
    /// <summary>WAIT gates CPU execution while peripheral clocks continue running.</summary>
    public bool Waiting { get; private set; }

    private void AdvanceWaiting(ulong maximum)
    {
        // A pending eligible interrupt may already exist when WAIT is written,
        // or a host GPIO may have asserted one between emulation calls.
        int entry = Cpu.SampleInterrupts(ignoreReturnDelay: true);
        if (entry == 0)
        {
            ulong next = Math.Min(maximum, _nextSample - Cycles);
            for (int timer = 0; timer < _timerPhases.Length; timer++)
            {
                if ((_memory[TimerBase(timer)] & 0x2000) == 0)
                {
                    continue;
                }
                ulong frequency = TimerSourceHz(timer);
                if (frequency == 0)
                {
                    continue;
                }
                ulong period = (65536UL - _memory[TimerPreload(timer)]) * TimebaseHz * TimerDivider(timer);
                next = Math.Min(next, DivideUp(period - _timerPhases[timer], frequency));
            }
            for (int timer = 0; timer < _timebasePhases.Length; timer++)
            {
                ushort control = _memory[0x78b0 + timer];
                int which = timer * 4 + (control & 3);
                if ((control & 0x2000) != 0 && which != 0)
                {
                    next = Math.Min(next, DivideUp(TimebaseHz - _timebasePhases[timer], 1UL << (which - 1)));
                }
            }
            ulong phase = Cycles % FrameCycles;
            ulong blank = FrameCycles * 9 / 10;
            next = Math.Min(next, phase < blank ? blank - phase : FrameCycles - phase);
            Advance(next);
            entry = Cpu.SampleInterrupts(ignoreReturnDelay: true);
        }
        if (entry != 0)
        {
            Waiting = false;
            AdvanceCpuCycles(entry, CpuClockHz);
        }
    }

    private static ulong DivideUp(ulong value, ulong divisor)
    {
        return value / divisor + (value % divisor == 0 ? 0UL : 1UL);
    }
}
