// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/machine.cpp. GPL951xx reference copyright David Haywood.
namespace GeneralPlus.Core.Hardware;

public sealed partial class Gpl951xx
{
    private ushort ReadPeripheral(uint address)
    {
        int counterTimer = TimerIndex(address);
        if (counterTimer >= 0
            && address == (counterTimer is 4 or 5 ? 0x7a2a + counterTimer - 4 : TimerBase(counterTimer) + 4))
        {
            // Counters advance continuously between overflow edges.
            CatchUpPeripherals();
            return ReadTimerCount(counterTimer);
        }
        if (address >= 0x7b80 && address <= 0x7b9f)
        {
            return RequireSound().ReadControl(address - 0x7b80);
        }
        if (address >= 0x7860 && address < 0x7890 && ((address - 0x7860) % 8) < 2)
        {
            uint port = (address - 0x7860) / 8;
            uint first = 0x7860 + port * 8;
            ushort latch = _memory[first + 1];
            if (address == first + 1)
            {
                return latch;
            }
            ushort direction = _memory[first + 2];
            return (ushort)((ReadInputPins((int)port) & ~direction) | (latch & direction));
        }
        if (address >= 0x7c00 && address <= 0x7dff)
        {
            return RequireSound().ReadRegister(address - 0x7c00);
        }
        if (address >= 0x7e00 && address <= 0x7fff)
        {
            return RequireSound().ReadPhaseRegister(address - 0x7e00);
        }

        ushort value = _memory[address];
        switch (address)
        {
            case 0x705a:
                return InVerticalBlank ? (ushort)0x12 : (ushort)0;

            case 0x70e0:
                _rng ^= _rng << 13;
                _rng ^= _rng >> 17;
                _rng ^= _rng << 5;
                return (ushort)(_rng & 0x7fff);

            case 0x780f:
                return 2;

            case 0x7802:
                return PowerKeyPressed ? (ushort)1 : (ushort)0;

            case 0x7818:
            case 0x7840:
                return 0;

            case 0x7819:
                return (ushort)(value & ~2);

            case 0x78a0:
                value = (ushort)(_memory[0x78a0] & 3);
                for (int channel = 0; channel < 2; channel++)
                {
                    if ((_memory[0x78f0 + channel * 8] & 0x8000) != 0)
                    {
                        value |= (ushort)(0x10 << channel);
                    }
                }
                return value;

            case 0x78a1:
                value = (ushort)((_memory[0x79b3] >> 15) & 1);
                for (int timer = 0; timer < 3; timer++)
                {
                    if ((_memory[0x78b0 + timer] & 0x8000) != 0)
                    {
                        value |= (ushort)(0x100 << timer);
                    }
                }
                return value;

            case 0x78a2:
                value = 0;
                for (int timer = 0; timer < 8; timer++)
                {
                    if ((_memory[TimerBase(timer)] & 0x8000) != 0)
                    {
                        value |= (ushort)(0x100 << timer);
                    }
                }
                return value;

            case 0x78f1:
            case 0x78f9:
                return 0xffff;

            case 0x78f2:
            case 0x78fa:
                int count = _dacFifos[(address - 0x78f2) / 8].Count;
                value = (ushort)((value & 0xfff0) | (count & 15));
                if (count == 16)
                {
                    value |= 0x8000;
                }
                return value;

            case 0x79f4:
                return 1;

            case 0x79b4:
                return ReadMicrophone();

            default:
                return value;
        }
    }

    // Registers 0x7000-0x7fff whose reads have no side effects and whose
    // contents change only at peripheral edges or register writes.
    private static readonly bool[] EdgeStableRegisters = CreateEdgeStableRegisterTable();

    private static bool[] CreateEdgeStableRegisterTable()
    {
        var table = new bool[0x1000];
        for (uint address = 0x7000; address < 0x8000; address++)
        {
            int timer = TimerIndex(address);
            bool timerCounter = timer >= 0
                && address == (timer is 4 or 5 ? 0x7a2a + timer - 4 : TimerBase(timer) + 4);
            table[address - 0x7000] = !timerCounter
                && address != 0x70e0 // random number generator advances on read
                && address != 0x79b4 // microphone data read consumes a sample
                && address is not (>= 0x7b40 and <= 0x7b48) // SPI controller
                && address is not (>= 0x7b80 and <= 0x7fff); // sound processor
        }
        return table;
    }

    /// <summary>
    /// Whether a register read has no side effects and returns contents that
    /// change only at peripheral edges or register writes. Edges are processed
    /// before the instruction that follows them, so such reads are current
    /// without converting pending CPU time.
    /// </summary>
    private static bool IsEdgeStableRegister(uint address)
    {
        return address - 0x7000 < 0x1000 && EdgeStableRegisters[address - 0x7000];
    }

    /// <summary>Before a register read: bring machine time up to date unless the register cannot depend on it.</summary>
    private void PrepareRegisterRead(uint address)
    {
        if (!IsEdgeStableRegister(address))
        {
            UpdateMachineTime();
        }
    }

    /// <summary>Before a register write: complete state accumulated under the old value.</summary>
    private void PrepareRegisterWrite(uint address)
    {
        if (!IsTimeIndependentRegisterWrite(address))
        {
            SynchronizePeripherals();
        }
    }

    private void WritePeripheral(uint address, ushort old, ushort value)
    {
        // The bus has already caught up peripheral state under the old value.
        WriteRegister(address, old, value);
        if (IsTimeIndependentRegisterWrite(address))
        {
            return;
        }
        // Writes can change interrupt enables and sources, enable timers,
        // change periods or select another clock, moving the next edge.
        UpdateInterrupts();
        ScheduleNextEvent();
    }

    /// <summary>
    /// Registers whose writes neither depend on elapsed time nor affect
    /// interrupt sources or peripheral edges, so they need no catch-up,
    /// interrupt refresh or rescheduling. Firmware streams to these: the I80
    /// LCD data latch and strobe (one pair per pixel) and the SPI controller.
    /// </summary>
    private static bool IsTimeIndependentRegisterWrite(uint address)
    {
        return address is 0x7050 or 0x705b or (>= 0x7b40 and <= 0x7b48);
    }

    private void WriteRegister(uint address, ushort old, ushort value)
    {
        if (address >= 0x7860 && address < 0x7890 && ((address - 0x7860) % 8) == 0)
        {
            // Data and buffer writes update the same output latch. Data reads
            // sample pins; buffer reads return the programmed latch.
            _memory[address + 1] = value;
            UpdateMotionBus(address);
            return;
        }
        UpdateMotionBus(address);
        if (address >= 0x7b80 && address <= 0x7b9f)
        {
            RequireSound().WriteControl(address - 0x7b80, value);
            return;
        }
        if (address >= 0x7c00 && address <= 0x7dff)
        {
            RequireSound().WriteRegister(address - 0x7c00, value);
            AudioWrites++;
            return;
        }
        if (address >= 0x7e00 && address <= 0x7fff)
        {
            RequireSound().WritePhaseRegister(address - 0x7e00, value);
            return;
        }
        if (address >= 0x7a80 && address < 0x7a90)
        {
            int channel = (int)((address - 0x7a80) / 8);
            int register = (int)((address - 0x7a80) % 8);
            if (register == 3)
            {
                _dmaLatched[channel] = true;
            }
            if ((register == 0 || register == 3) && (_memory[0x7a80 + channel * 8] & 1) != 0
                && _dmaLatched[channel])
            {
                Dma(channel);
            }
            return;
        }

        int timer = TimerIndex(address);
        if (timer >= 0 && address == TimerBase(timer))
        {
            _memory[address] = (ushort)((old & 0x8000) | (value & 0x7fff));
            if ((value & 0x8000) != 0)
            {
                _memory[address] &= 0x7fff;
            }
            if (((old ^ value) & 0x2000) != 0)
            {
                _timerPhases[timer] = 0;
            }
            UpdateInterrupts();
            return;
        }
        if (address >= 0x78b0 && address <= 0x78b2)
        {
            _memory[address] = (ushort)(value & 0x7fff);
            _timebasePhases[address - 0x78b0] = 0;
            UpdateInterrupts();
            return;
        }

        switch (address)
        {
            case 0x7050:
                WriteDisplayControl(value);
                break;

            case 0x78a0:
                _memory[address] = (ushort)(old & 3 & ~value);
                UpdateInterrupts();
                break;

            case 0x78a6:
                UpdateInterrupts();
                break;

            case 0x7809:
                if ((old & 0x4000) != 0 && (value & 0x4000) == 0)
                {
                    Waiting = false;
                    Sleeping = true;
                    Array.Clear(_dac);
                }
                break;

            case 0x79b3:
                _memory[address] = (ushort)((old & 0xb01f) | (value & 0x4fe0));
                if ((value & 0x8000) != 0)
                {
                    _memory[address] &= 0x7fff;
                }
                UpdateInterrupts();
                break;

            case 0x7807:
            case 0x7817:
                OnCpuClockWritten();
                break;

            case 0x780c:
                if (value == 0x5005 && !Sleeping)
                {
                    Waiting = true;
                }
                break;

            case 0x780d:
                if (value == 0x500a)
                {
                    Waiting = false;
                    Sleeping = true;
                    Array.Clear(_dac);
                }
                break;

            case 0x78ab:
            case 0x78ac:
            case 0x78ad:
            case 0x78ae:
            case 0x7abf:
                _memory[address] = (ushort)(old & ~value);
                break;

            case 0x7063:
                _memory[address] = (ushort)(old & ~value);
                UpdateInterrupts();
                break;

            case 0x78f0:
            case 0x78f8:
                _memory[address] = (ushort)(value & 0x7fff);
                UpdateInterrupts();
                break;

            case 0x78f1:
            case 0x78f9:
                Queue<ushort> fifo = _dacFifos[(address - 0x78f1) / 8];
                if (fifo.Count < 16)
                {
                    fifo.Enqueue(value);
                }
                AudioWrites++;
                break;

            case 0x78f2:
            case 0x78fa:
                if ((value & 0x100) != 0)
                {
                    _dacFifos[(address - 0x78f2) / 8].Clear();
                }
                break;

            case 0x79a1:
                _memory[address] = (ushort)(value & ~0x8070);
                if ((value & 0x40) != 0)
                {
                    _memory[address] |= 0x8080;
                    _memory[0x79a2] = ConvertAdc(value & 7);
                }
                break;

            case 0x79f3:
                byte? result = Rtc.Request(value, (byte)_memory[0x79f1], (byte)_memory[0x79f2]);
                if (result.HasValue)
                {
                    _memory[0x79f5] = result.Value;
                }
                break;

            case 0x7af0:
                _memory[address] = (ushort)((value >> 8) | (value << 8));
                break;
        }
    }

    private ISoundProcessor RequireSound()
    {
        return _sound;
    }
}
