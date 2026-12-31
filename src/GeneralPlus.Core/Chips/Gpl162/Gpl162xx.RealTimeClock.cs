// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Chips.Gpl162;

// The scheduler of the real-time clock, as in the GPL162002A programming guide. Its divider is taken
// to run freely from the crystal, so its ticks follow from the time alone.
// The clock's hours, minutes and seconds and its alarm are not modelled.
public sealed partial class Gpl162xx
{
    private const uint ClockControl = 0x7934;
    private const uint ClockInterruptStatus = 0x7935;
    private const uint ClockInterruptEnable = 0x7936;
    private const ushort ClockEnabled = 0x8000;
    private const ushort ClockCounting = 0x0600;
    // The scheduler has the same bit in all three registers.
    private const ushort SchedulerBit = 0x0100;
    private const int SlowestSchedulerHz = 16;

    private void MapClockRegisters(RegisterMap map)
    {
        const RegisterTiming write = RegisterTiming.WriteCompletesElapsedTime | RegisterTiming.WriteMovesEdges;
        map.Declare(ClockControl, ClockInterruptEnable, RegisterTiming.ReadsCurrentTime | write);
        map.MapWrite(ClockControl, (address, _, value) =>
        {
            _memory[address] = value;
            if ((value & ClockCounting) != 0)
            {
                NoteUnmodelled("real-time clock count or alarm");
            }
        });
        map.MapWrite(ClockInterruptStatus, (address, old, value) => _memory[address] = (ushort)(old & ~value));
    }

    private bool SchedulerRuns => (_memory[ClockControl] & (ClockEnabled | SchedulerBit)) == (ClockEnabled | SchedulerBit);

    private bool SchedulerFlag => (_memory[ClockInterruptStatus] & SchedulerBit) != 0;

    private bool SchedulerInterruptPending => SchedulerFlag && (_memory[ClockInterruptEnable] & SchedulerBit) != 0;

    // 16 Hz, doubling with each selection up to 2048 Hz.
    private long SchedulerPeriod => (ClockHz / SlowestSchedulerHz) >> (_memory[ClockControl] & 7);

    /// <summary>Sets the scheduler's flag when a tick lies after one time and not after the other.</summary>
    private void AdvanceScheduler(long from, long to)
    {
        if (SchedulerRuns && from / SchedulerPeriod != to / SchedulerPeriod)
        {
            _memory[ClockInterruptStatus] |= SchedulerBit;
        }
    }

    /// <summary>Cycles from a time until the scheduler sets its clear flag.</summary>
    private long CyclesUntilSchedulerTick(long time)
    {
        return SchedulerRuns && !SchedulerFlag ? SchedulerPeriod - (time % SchedulerPeriod) : long.MaxValue;
    }
}
