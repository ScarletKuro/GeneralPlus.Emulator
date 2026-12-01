// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/machine.cpp. GPL951xx reference copyright David Haywood.
namespace GeneralPlus.Core.Hardware;

public sealed partial class Gpl951xx
{
    private static int TimerIndex(uint address)
    {
        if (address >= 0x7a00 && address <= 0x7a1c)
        {
            return (int)((address - 0x7a00) / 8);
        }
        if ((address >= 0x7a20 && address <= 0x7a23) || address is 0x7a2a or 0x7a2b)
        {
            return (address & 1) != 0 ? 5 : 4;
        }
        if (address >= 0x78e0 && address <= 0x78ec)
        {
            return 6 + (int)((address - 0x78e0) / 8);
        }

        return -1;
    }

    private static int TimerBase(int timer)
    {
        if (timer < 4)
        {
            return 0x7a00 + timer * 8;
        }
        if (timer < 6)
        {
            return 0x7a20 + timer - 4;
        }

        return 0x78e0 + (timer - 6) * 8;
    }

    private static int TimerPreload(int timer)
    {
        if (timer < 4)
        {
            return 0x7a02 + timer * 8;
        }
        if (timer < 6)
        {
            return 0x7a24 + timer - 4;
        }

        return 0x78e2 + (timer - 6) * 8;
    }

    private ulong TimerSourceHz(int timer)
    {
        switch (_memory[TimerBase(timer)] & 15)
        {
            case 0:
            case 1:
                return SystemClockHz;
            case 2:
                return 32768;
            case 3:
                return 8192;
            case 4:
                return 4096;
            default:
                // External/chained clock sources are not synthesized here.
                return 0;
        }
    }

    private ulong TimerDivider(int timer)
    {
        return (_memory[TimerBase(timer)] & 15) switch
        {
            0 => 2,
            1 => 256,
            _ => 1
        };
    }

    private ushort ReadTimerCount(int timer)
    {
        ulong scale = TimebaseHz * TimerDivider(timer);
        return (ushort)(_memory[TimerPreload(timer)] + _timerPhases[timer] / scale);
    }

    private void AdvanceTimers(ulong count)
    {
        for (int timer = 0; timer < 8; timer++)
        {
            if ((_memory[TimerBase(timer)] & 0x2000) == 0)
            {
                continue;
            }

            ulong period = (65536UL - _memory[TimerPreload(timer)]) * TimebaseHz * TimerDivider(timer);
            UInt128 phase = (UInt128)_timerPhases[timer] + (UInt128)count * TimerSourceHz(timer);
            while (phase >= period)
            {
                phase -= period;
                TimerTick(timer);
            }
            _timerPhases[timer] = (ulong)phase;
        }
    }

    /// <summary>Master ticks until the next enabled timer overflows.</summary>
    private ulong TicksUntilTimerEdge()
    {
        ulong next = ulong.MaxValue;
        for (int timer = 0; timer < 8; timer++)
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
            ulong phase = _timerPhases[timer];
            if (phase >= period)
            {
                // Reconfiguration shortened the period below the elapsed
                // phase; the timer overflows on the next advance.
                return 0;
            }
            next = Math.Min(next, DivideUp(period - phase, frequency));
        }
        return next;
    }

    /// <summary>Master ticks until the next enabled timebase sets its flag.</summary>
    private ulong TicksUntilTimebaseEdge()
    {
        ulong next = ulong.MaxValue;
        for (int timer = 0; timer < 3; timer++)
        {
            ushort control = _memory[0x78b0 + timer];
            int which = timer * 4 + (control & 3);
            if ((control & 0x2000) != 0 && which != 0)
            {
                next = Math.Min(next, DivideUp(TimebaseHz - _timebasePhases[timer], 1UL << (which - 1)));
            }
        }
        return next;
    }

    private void TimerTick(int timer)
    {
        _memory[TimerBase(timer)] |= 0x8000;
        // MICADC auto sampling currently follows Timer F. Other trigger selections
        // and analog conversion delays still need hardware documentation.
        if (timer == 5)
        {
            MicrophoneTick();
        }
        if (timer < 6)
        {
            return;
        }

        int channel = timer - 6;
        int address = 0x78f0 + channel * 8;
        if ((_memory[address] & 0x2000) != 0 && _dacFifos[channel].TryDequeue(out ushort sample))
        {
            _dac[channel] = (short)sample;
        }
        if ((_memory[address] & 0x6000) == 0x6000
            && _dacFifos[channel].Count <= ((_memory[address + 2] >> 4) & 15))
        {
            _memory[address] |= 0x8000;
        }
    }

    private void AdvanceTimebases(ulong count)
    {
        for (int timer = 0; timer < 3; timer++)
        {
            if ((_memory[0x78b0 + timer] & 0x2000) == 0)
            {
                continue;
            }

            int which = timer * 4 + (_memory[0x78b0 + timer] & 3);
            if (which == 0)
            {
                continue;
            }

            ulong frequency = 1UL << (which - 1);
            UInt128 phase = (UInt128)_timebasePhases[timer] + (UInt128)count * frequency;
            while (phase >= TimebaseHz)
            {
                phase -= TimebaseHz;
                _memory[0x78b0 + timer] |= 0x8000;
            }
            _timebasePhases[timer] = (ulong)phase;
        }
    }

    private void UpdateInterrupts()
    {
        bool timebase0 = (_memory[0x78b0] & 0xc000) == 0xc000;
        bool timebase1 = (_memory[0x78b1] & 0xc000) == 0xc000;
        bool timebase2 = (_memory[0x78b2] & 0xc000) == 0xc000;
        Cpu.SetInterruptLine(8, timebase0 || timebase1);
        Cpu.SetInterruptLine(7, timebase2);
        Cpu.SetInterruptLine(2, (_memory[0x79b3] & 0xc000) == 0xc000);
        Cpu.SetInterruptLine(3, (_memory[0x78a0] & _memory[0x78a6] & 3) != 0);

        bool timerPending = false;
        for (int timer = 0; timer < 8; timer++)
        {
            timerPending |= (_memory[TimerBase(timer)] & 0xc000) == 0xc000;
        }

        Cpu.SetInterruptLine(5, timerPending);
        Cpu.SetInterruptLine(1,
            (_memory[0x78f0] & 0xc000) == 0xc000 || (_memory[0x78f8] & 0xc000) == 0xc000);
        Cpu.SetInterruptLine(6, (_memory[0x7062] & _memory[0x7063]) != 0);
    }
}
