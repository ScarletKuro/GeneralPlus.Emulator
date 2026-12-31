// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Peripherals.Timers;

namespace GeneralPlus.Core.Chips.Gpl162;

public sealed partial class Gpl162xx
{
    private const int TimerCount = 6;
    // Timers A-D interrupt; E clocks the DACs.
    private const int InterruptTimers = 4;
    private const int TimerSource = 15;
    private const uint TimebaseControl = 0x78b0;
    private readonly long[] _timerPhases = new long[TimerCount];
    private readonly long[] _timebasePhases = new long[3];
    private long _timerTime;

    private static uint TimerControl(int timer) => 0x78c0 + ((uint)timer * 8);

    private static int TimerIndex(uint address) => (int)(address - 0x78c0) / 8;

    private void MapTimerRegisters(RegisterMap map)
    {
        const RegisterTiming write = RegisterTiming.WriteCompletesElapsedTime | RegisterTiming.WriteMovesEdges;
        for (int timer = 0; timer < TimerCount; timer++)
        {
            uint control = TimerControl(timer);
            map.Declare(control, control + 4, RegisterTiming.ReadsCurrentTime | write);
            map.MapWrite(control, WriteTimerControl);
            map.MapWrite(control + 2, (address, _, _) => RestartTimer(TimerIndex(address)));
            map.MapRead(control + 4, address => ReadTimerCount(TimerIndex(address)));
        }
        map.Declare(TimebaseControl, TimebaseControl + 2, RegisterTiming.ReadsCurrentTime | write);
        map.MapWrite(TimebaseControl, TimebaseControl + 2, WriteTimebaseControl);
    }

    /// <summary>A new preload starts the count from it.</summary>
    private void RestartTimer(int timer)
    {
        _timerPhases[timer] = 0;
        if (timer == DacTimer)
        {
            RestartDacTimerClock();
        }
    }

    /// <summary>Bit 15 reads as the overflow flag and is cleared by writing one; toggling bit 13 restarts the count.</summary>
    private void WriteTimerControl(uint address, ushort old, ushort value)
    {
        int timer = TimerIndex(address);
        _memory[address] = (ushort)((old & ~value & 0x8000) | (value & 0x7fff));
        if (((old ^ value) & 0x2000) != 0)
        {
            _timerPhases[timer] = (long)TimerClock.EdgePhase(value, Cycles, ClockHz);
        }
        if (timer == DacTimer && ((old ^ value) & (0x2000 | TimerSource)) != 0)
        {
            RestartDacTimerClock();
        }
        if ((value & 0x2000) == 0)
        {
            return;
        }
        char name = (char)('A' + timer);
        if (TimerClock.SourceHz(value, ClockHz) == 0)
        {
            NoteUnmodelled($"timer {name} clock source {value & 15}");
        }
        if ((value & 0x70) != 0x60)
        {
            NoteUnmodelled($"timer {name} gate {(value >> 4) & 7}");
        }
        if (timer >= InterruptTimers && (value & 0x4000) != 0)
        {
            NoteUnmodelled($"timer {name} interrupt");
        }
    }

    private void WriteTimebaseControl(uint address, ushort old, ushort value)
    {
        _memory[address] = (ushort)(value & 0x7fff);
        _timebasePhases[address - TimebaseControl] = 0;
    }

    private ushort ReadTimerCount(int timer)
    {
        uint control = TimerControl(timer);
        long scale = ClockHz * (long)TimerClock.Divider(_memory[control]);
        return (ushort)(_memory[control + 2] + (_timerPhases[timer] / scale));
    }

    /// <summary>CPU cycles times the source rate between overflows of a timer.</summary>
    private long TimerPeriod(uint control)
    {
        return (65536L - _memory[control + 2]) * ClockHz * (long)TimerClock.Divider(_memory[control]);
    }

    /// <summary>The rate an enabled timer counts its source at; 0 when it does not run.</summary>
    private long TimerRate(uint control)
    {
        ushort value = _memory[control];
        return (value & 0x2000) == 0 ? 0 : (long)TimerClock.SourceHz(value, ClockHz);
    }

    private long TimebaseRate(int timebase)
    {
        ushort value = _memory[TimebaseControl + timebase];
        return (value & 0x2000) == 0 ? 0 : (long)TimerClock.TimebaseHz(timebase, value);
    }

    /// <summary>Bring timers and timebases up to the CPU's time, setting the flags of those that overflowed.</summary>
    private void AdvanceTimers()
    {
        long elapsed = Cpu.PendingCycles - _timerTime;
        _timerTime = Cpu.PendingCycles;
        if (elapsed == 0)
        {
            return;
        }
        AdvanceScheduler(_timerTime - elapsed, _timerTime);
        for (int timer = 0; timer < TimerCount; timer++)
        {
            uint control = TimerControl(timer);
            long rate = TimerRate(control);
            if (rate != 0)
            {
                Advance(ref _timerPhases[timer], elapsed * rate, TimerPeriod(control), control);
            }
        }
        for (int timebase = 0; timebase < _timebasePhases.Length; timebase++)
        {
            Advance(ref _timebasePhases[timebase], elapsed * TimebaseRate(timebase), ClockHz, TimebaseControl + (uint)timebase);
        }
    }

    // Carries the fraction of a count across each overflow.
    private void Advance(ref long phase, long amount, long period, uint control)
    {
        phase += amount;
        if (phase >= period)
        {
            phase %= period;
            _memory[control] |= 0x8000;
        }
    }

    /// <summary>Cycles from the last advance until a clear flag sets; later overflows change nothing the CPU can see.</summary>
    private long CyclesUntilTimerEdge()
    {
        long next = CyclesUntilSchedulerTick(_timerTime);
        for (int timer = 0; timer < TimerCount; timer++)
        {
            uint control = TimerControl(timer);
            next = Math.Min(next, CyclesUntilFlag(control, TimerRate(control), TimerPeriod(control), _timerPhases[timer]));
        }
        for (int timebase = 0; timebase < _timebasePhases.Length; timebase++)
        {
            next = Math.Min(next, CyclesUntilFlag(TimebaseControl + (uint)timebase, TimebaseRate(timebase), ClockHz,
                _timebasePhases[timebase]));
        }
        return next;
    }

    private long CyclesUntilFlag(uint control, long rate, long period, long phase)
    {
        if (rate == 0 || (_memory[control] & 0x8000) != 0)
        {
            return long.MaxValue;
        }
        return (Math.Max(period - phase, 0) + rate - 1) / rate;
    }
}
