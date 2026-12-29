// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/machine.cpp. GPL951xx reference copyright David Haywood.
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Peripherals.Timers;

namespace GeneralPlus.Core.Chips.Gpl951;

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
            return 0x7a00 + (timer * 8);
        }
        if (timer < 6)
        {
            return 0x7a20 + timer - 4;
        }

        return 0x78e0 + ((timer - 6) * 8);
    }

    /// <summary>Counter registers of timers A-H, which advance continuously between overflow edges.</summary>
    private static bool IsTimerCounter(uint address)
    {
        int timer = TimerIndex(address);
        return timer >= 0 && address == TimerCounter(timer);
    }

    private static int TimerCounter(int timer)
    {
        return timer is 4 or 5 ? 0x7a2a + timer - 4 : TimerBase(timer) + 4;
    }

    private void MapTimerRegisters(RegisterMap map)
    {
        for (int timer = 0; timer < _timerPhases.Length; timer++)
        {
            map.MapRead((uint)TimerCounter(timer), ReadTimerCounter);
            map.MapWrite((uint)TimerBase(timer), WriteTimerControl);
        }
        map.MapWrite(0x78b0, 0x78b2, WriteTimebaseControl);
    }

    private ushort ReadTimerCounter(uint address)
    {
        CatchUpPeripherals();
        return ReadTimerCount(TimerIndex(address));
    }

    /// <summary>Bit 15 reads as the overflow flag and is cleared by writing one; toggling bit 13 restarts the count.</summary>
    private void WriteTimerControl(uint address, ushort old, ushort value)
    {
        int timer = TimerIndex(address);
        _memory[address] = (ushort)((old & 0x8000) | (value & 0x7fff));
        if ((value & 0x8000) != 0)
        {
            _memory[address] &= 0x7fff;
        }
        if (((old ^ value) & 0x2000) != 0)
        {
            ulong gate = TimerGate.RateHz(value);
            ulong counted = gate == 0 ? Cycles : TimerGate.OpenTicks(gate, Cycles, TimebaseHz);
            _timerPhases[timer] = TimerClock.EdgePhase(value, counted, TimebaseHz);
        }
        UpdateInterrupts();
        ReportPwmOutput(timer);
    }

    private void WriteTimebaseControl(uint address, ushort old, ushort value)
    {
        _memory[address] = (ushort)(value & 0x7fff);
        _timebasePhases[address - 0x78b0] = 0;
        UpdateInterrupts();
    }

    private static int TimerPreload(int timer)
    {
        return timer switch
        {
            < 4 => 0x7a02 + (timer * 8),
            < 6 => 0x7a24 + timer - 4,
            _ => 0x78e2 + ((timer - 6) * 8)
        };
    }

    /// <summary><see cref="TimerClock.SourceHz"/>, reading SYSCLK into <paramref name="systemClockHz"/> when it is still 0 and needed.</summary>
    private ulong TimerSourceHz(ushort control, ref ulong systemClockHz)
    {
        if ((control & 15) <= 1 && systemClockHz == 0)
        {
            systemClockHz = SystemClockHz;
        }
        return TimerClock.SourceHz(control, systemClockHz);
    }

    private static ulong TimerDivider(int timer, ushort control)
    {
        // Timer F counts the system clock itself.
        return timer == 5 && (control & 15) == 0 ? 1 : TimerClock.Divider(control);
    }

    /// <summary>Master ticks times the source rate between overflows of a timer.</summary>
    private ulong TimerPeriod(int timer, ushort control)
    {
        return (65536UL - _memory[TimerPreload(timer)]) * TimebaseHz * TimerDivider(timer, control);
    }

    private ushort ReadTimerCount(int timer)
    {
        ulong scale = TimebaseHz * TimerDivider(timer, _memory[TimerBase(timer)]);
        return (ushort)(_memory[TimerPreload(timer)] + (_timerPhases[timer] / scale));
    }

    // Timers G and H feed the DACs, whose output audio samples mix.
    private const int FirstDacTimer = 6;

    /// <summary>
    /// Advance timers <paramref name="first"/> up to <paramref name="last"/> by
    /// <paramref name="count"/> master ticks, through a span ending at master tick
    /// <paramref name="end"/>, from which overflow times are counted back.
    /// </summary>
    private void AdvanceTimers(ulong count, ulong end, int first, int last)
    {
        if (count == 0)
        {
            return;
        }
        // Read once a timer needs it: overflows only set flags and play values.
        ulong systemClockHz = 0;
        for (int timer = first; timer <= last; timer++)
        {
            ushort control = _memory[TimerBase(timer)];
            if ((control & 0x2000) == 0)
            {
                continue;
            }

            ulong period = TimerPeriod(timer, control);
            ulong frequency = TimerSourceHz(control, ref systemClockHz);
            ulong gate = TimerGate.RateHz(control);
            if (gate != 0)
            {
                AdvanceGatedTimer(timer, count, end, period, frequency, gate);
                continue;
            }
            // The phase stays below the period, under 2^50; the product is
            // below 2^63 while the span is below 2^35 master ticks.
            if (count < 1UL << 35)
            {
                ulong phase = _timerPhases[timer] + (count * frequency);
                while (phase >= period)
                {
                    phase -= period;
                    // The remaining phase is the time since this overflow.
                    TimerTick(timer, end - (phase / frequency));
                }
                _timerPhases[timer] = phase;
            }
            else
            {
                UInt128 phase = _timerPhases[timer] + ((UInt128)count * frequency);
                while (phase >= period)
                {
                    phase -= period;
                    TimerTick(timer, end - (ulong)(phase / frequency));
                }
                _timerPhases[timer] = (ulong)phase;
            }
        }
    }

    private void AdvanceGatedTimer(int timer, ulong count, ulong end, ulong period, ulong frequency, ulong gate)
    {
        ulong open = TimerGate.OpenTicks(gate, end, TimebaseHz);
        ulong counted = open - TimerGate.OpenTicks(gate, end - count, TimebaseHz);
        UInt128 phase = _timerPhases[timer] + ((UInt128)counted * frequency);
        while (phase >= period)
        {
            phase -= period;
            TimerTick(timer, TimerGate.TimeOf(gate, open - (ulong)(phase / frequency), TimebaseHz));
        }
        _timerPhases[timer] = (ulong)phase;
    }

    /// <summary>Master ticks until the next enabled timer overflow that changes anything the CPU can see.</summary>
    /// <remarks>
    /// Other overflows are no edges: the timer's phase just advances through
    /// them when peripherals catch up. Any write that could change which
    /// overflow matters (a timer or DAC control write, a DAC FIFO write)
    /// re-evaluates the edges.
    /// </remarks>
    private ulong TicksUntilTimerEdge()
    {
        ulong next = ulong.MaxValue;
        ulong systemClockHz = 0;
        for (int timer = 0; timer < 8; timer++)
        {
            ushort control = _memory[TimerBase(timer)];
            if ((control & 0x2000) == 0)
            {
                continue;
            }
            ulong overflows = OverflowsUntilEdge(timer, control);
            ulong frequency = TimerSourceHz(control, ref systemClockHz);
            if (overflows == 0 || frequency == 0)
            {
                continue;
            }
            ulong period = TimerPeriod(timer, control);
            ulong phase = _timerPhases[timer];
            if (phase >= period)
            {
                // Reconfiguration shortened the period below the elapsed
                // phase; the timer overflows on the next advance.
                return 0;
            }
            ulong ticks = DivideUp((overflows * period) - phase, frequency);
            ulong gate = TimerGate.RateHz(control);
            if (gate != 0)
            {
                ulong open = TimerGate.OpenTicks(gate, Cycles, TimebaseHz);
                ticks = TimerGate.TimeOf(gate, open + ticks, TimebaseHz) - Cycles;
            }
            next = Math.Min(next, ticks);
        }
        return next;
    }

    /// <summary>
    /// Which coming overflow of an enabled timer is the first to change
    /// anything the CPU can see, counting from 1; 0 for none.
    /// </summary>
    /// <remarks>
    /// Any overflow sets the timer's flag, which with the flag clear is a
    /// change (and an interrupt source). Otherwise timers A-E change nothing.
    /// Timer F samples the microphone at every overflow. Timers G and H play
    /// the next DAC FIFO value: audio output, which catching up produces in
    /// time order, and a FIFO count, which reading the DAC status catches up
    /// first. They change the CPU's view only by setting a clear refill flag,
    /// at the overflow that leaves the FIFO at its threshold or below.
    /// </remarks>
    private ulong OverflowsUntilEdge(int timer, ushort control)
    {
        if ((control & 0x8000) == 0 || timer == 5)
        {
            return 1;
        }
        if (timer < 5)
        {
            return 0;
        }
        int channel = timer - 6;
        ushort dacControl = _memory[0x78f0 + (channel * 8)];
        // The refill flag needs the DAC and its refill enabled (bits 13 and 14) and is set at most once.
        if ((dacControl & 0x6000) != 0x6000 || (dacControl & 0x8000) != 0)
        {
            return 0;
        }
        int threshold = (_memory[0x78f2 + (channel * 8)] >> 4) & 15;
        int count = _dacFifos[channel].Count;
        // Each overflow plays one value while the FIFO holds any.
        return count <= threshold ? 1UL : (ulong)(count - threshold);
    }

    /// <summary>Master ticks until the next enabled timebase sets its flag.</summary>
    private ulong TicksUntilTimebaseEdge()
    {
        ulong next = ulong.MaxValue;
        for (int timer = 0; timer < 3; timer++)
        {
            ushort control = _memory[0x78b0 + timer];
            ulong frequency = TimerClock.TimebaseHz(timer, control);
            if ((control & 0x2000) != 0 && frequency != 0)
            {
                next = Math.Min(next, DivideUp(TimebaseHz - _timebasePhases[timer], frequency));
            }
        }
        return next;
    }

    /// <summary>A <paramref name="timer"/> overflow at master tick <paramref name="time"/>.</summary>
    private void TimerTick(int timer, ulong time)
    {
        _memory[TimerBase(timer)] |= 0x8000;
        // MICADC auto sampling currently follows Timer F. Other trigger selections
        // and analog conversion delays still need hardware documentation.
        if (timer == 5)
        {
            MicrophoneTick(time);
        }
        if (timer < 6)
        {
            return;
        }

        int channel = timer - 6;
        int address = 0x78f0 + (channel * 8);
        if ((_memory[address] & 0x2000) != 0 && _dacFifos[channel].TryDequeue(out ushort sample))
        {
            _dac[channel] = DacLevel(sample);
        }
        if ((_memory[address] & 0x6000) == 0x6000
            && _dacFifos[channel].Count <= ((_memory[address + 2] >> 4) & 15))
        {
            _memory[address] |= 0x8000;
        }
    }

    /// <summary>The level of a word sent to a DAC: two's complement, or offset binary with 0x8000 as silence.</summary>
    /// <remarks>
    /// Channel A's control has the format bit, C_AUDIO_Sign_En in the vendor's header. That bit of
    /// channel B's control says something else, and firmware sends both channels the format A selects.
    /// </remarks>
    private short DacLevel(ushort word)
    {
        return (short)((_memory[0x78f0] & DacSigned) != 0 ? word : word ^ 0x8000);
    }

    private void AdvanceTimebases(ulong count)
    {
        for (int timer = 0; timer < 3; timer++)
        {
            if ((_memory[0x78b0 + timer] & 0x2000) == 0)
            {
                continue;
            }

            ulong frequency = TimerClock.TimebaseHz(timer, _memory[0x78b0 + timer]);
            if (frequency == 0)
            {
                continue;
            }

            UInt128 phase = (UInt128)_timebasePhases[timer] + ((UInt128)count * frequency);
            while (phase >= TimebaseHz)
            {
                phase -= TimebaseHz;
                _memory[0x78b0 + timer] |= 0x8000;
            }
            _timebasePhases[timer] = (ulong)phase;
        }
    }

    private const uint DrivenInterruptLines = (1u << 0) | (1u << 1) | (1u << 2) | (1u << 3) | (1u << 5) | (1u << 6) | (1u << 7) | (1u << 8);

    private static uint Line(int line, bool asserted)
    {
        return asserted ? 1u << line : 0;
    }

    private void UpdateInterrupts()
    {
        bool timebase0 = (_memory[0x78b0] & 0xc000) == 0xc000;
        bool timebase1 = (_memory[0x78b1] & 0xc000) == 0xc000;
        bool timebase2 = (_memory[0x78b2] & 0xc000) == 0xc000;
        // P_INT_Priority1-3 move individual sources from their IRQ to the FIQ.
        ushort priority1 = _memory[0x78a3];
        ushort priority2 = _memory[0x78a4];
        ushort priority3 = _memory[0x78a5];
        bool fiq = false;
        bool Route(bool pending, bool toFiq)
        {
            fiq |= pending && toFiq;
            return pending && !toFiq;
        }

        bool timerIrq = false;
        for (int timer = 0; timer < 8; timer++)
        {
            timerIrq |= Route((_memory[TimerBase(timer)] & 0xc000) == 0xc000, (priority3 & (0x100 << timer)) != 0);
        }
        bool dacIrq = Route((_memory[0x78f0] & 0xc000) == 0xc000, (priority1 & 0x10) != 0)
            | Route((_memory[0x78f8] & 0xc000) == 0xc000, (priority1 & 0x20) != 0);
        bool microphoneIrq = Route((_memory[0x79b3] & 0xc000) == 0xc000, (priority2 & 1) != 0);
        int external = _memory[0x78a0] & _memory[0x78a6];
        bool externalIrq = Route((external & 1) != 0, (priority1 & 1) != 0)
            | Route((external & 2) != 0, (priority1 & 2) != 0);
        bool touchIrq = Route(_memory[0x7ac5] != 0 && (_memory[0x7ac0] & 0x400) != 0, (priority2 & 0x80) != 0);

        // CPU input lines 0 (FIQ), 1-3 and 5-8 (IRQ0-2 and IRQ4-7); line 4 is not driven here.
        uint asserted = Line(GeneralPlus.Core.Cpu.UnspCpu.FiqLine, fiq)
            | Line(8, timebase0 || timebase1)
            | Line(7, timebase2 || touchIrq)
            | Line(2, microphoneIrq)
            | Line(3, externalIrq)
            | Line(5, timerIrq)
            | Line(1, dacIrq)
            | Line(6, (_memory[0x7062] & _memory[0x7063]) != 0);
        Cpu.SetInterruptLines(DrivenInterruptLines, asserted);
    }
}
