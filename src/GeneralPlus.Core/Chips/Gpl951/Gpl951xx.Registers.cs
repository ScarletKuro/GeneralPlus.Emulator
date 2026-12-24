// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/machine.cpp. GPL951xx reference copyright David Haywood.
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Chips.Gpl951;

/// <summary>
/// The SoC's hardware registers: their timing and their handlers.
/// </summary>
/// <remarks>
/// Every register in 0x7000-0x7fff that the bus does not implement is
/// declared here. Registers without a handler hold the last written word.
/// Handlers of a subsystem live in its partial file (timers, GPIO, display,
/// DMA); the system, interrupt status, DAC, ADC and RTC handlers are below.
/// </remarks>
public sealed partial class Gpl951xx : IRegisterClock
{
    private void DeclareRegisters()
    {
        RegisterMap map = Bus.Registers;
        for (uint address = RegisterMap.First; address <= RegisterMap.Last; address++)
        {
            bool videoWindow = address is >= 0x7300 and < 0x7800;
            if (!videoWindow && !map.IsDeclared(address))
            {
                map.Declare(address, address, TimingOf(address));
            }
        }

        MapDisplayRegisters(map);
        MapGpioRegisters(map);
        MapTimerRegisters(map);
        _dma.MapRegisters(map);
        MapSoundRegisters(map);
        MapSystemRegisters(map);
        MapSpi0Registers(map);
        MapPwmRegisters(map);
        MapTouchRegisters(map);
        MapI2cRegisters(map);
    }

    private static RegisterTiming TimingOf(uint address)
    {
        RegisterTiming timing = IsEdgeStableRegister(address) ? RegisterTiming.None : RegisterTiming.ReadsCurrentTime;
        if (address == RtcRequest)
        {
            // The request reads or writes the RTC counter, which must be current.
            // Only write requests can move edges; its writer re-evaluates them.
            timing |= RegisterTiming.WriteCompletesElapsedTime;
        }
        else if (!IsTimeIndependentRegisterWrite(address))
        {
            // Writes can change interrupt enables and sources, enable timers,
            // change periods or select another clock, moving the next edge.
            timing |= RegisterTiming.WriteCompletesElapsedTime | RegisterTiming.WriteMovesEdges;
        }
        return timing;
    }

    // Registers 0x7000-0x7fff whose reads have no side effects and whose
    // contents change only at peripheral edges or register writes.
    private static readonly bool[] EdgeStableRegisters = CreateEdgeStableRegisterTable();

    private static bool[] CreateEdgeStableRegisterTable()
    {
        var table = new bool[0x1000];
        for (uint address = 0x7000; address < 0x8000; address++)
        {
            table[address - 0x7000] = !IsTimerCounter(address)
                && address != 0x70e0 // random number generator advances on read
                && address != 0x79b4 // microphone data read consumes a sample
                && address is not (0x7944 or 0x7ac9) // receive FIFO reads consume data
                && address is not (0x78f2 or 0x78fa) // DAC FIFO counts fall at overflows that are no edges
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

    /// <summary>P_RTC_Request: performs the access described by P_RTC_Addr and P_RTC_WriteData.</summary>
    private const uint RtcRequest = 0x79f3;

    /// <summary>
    /// Registers whose writes neither depend on elapsed time nor affect
    /// interrupt sources or peripheral edges, so they need no catch-up,
    /// interrupt refresh or rescheduling. Firmware streams to these: the I80
    /// LCD data latch and strobe (one pair per pixel), the SPI controller,
    /// the watchdog clear (not modelled) and the RTC request parameters
    /// P_RTC_Ctrl, P_RTC_Addr and P_RTC_WriteData, which only the request
    /// reads. Some firmware polls the RTC through these hundreds of
    /// thousands of times per second.
    /// </summary>
    private static bool IsTimeIndependentRegisterWrite(uint address)
    {
        return address is 0x7050 or 0x705b or (>= 0x7b40 and <= 0x7b48)
            or 0x780b or (>= 0x79f0 and <= 0x79f2);
    }

    void IRegisterClock.UpdateTime()
    {
        UpdateMachineTime();
    }

    void IRegisterClock.CompleteElapsedTime()
    {
        SynchronizePeripherals();
    }

    void IRegisterClock.ReevaluateEdges()
    {
        UpdateInterrupts();
        ScheduleNextEvent();
    }

    /// <summary>Sound processor registers: control, channel and phase banks.</summary>
    private void MapSoundRegisters(RegisterMap map)
    {
        map.MapRead(0x7b80, 0x7b9f, address => Sound.ReadControl(address - 0x7b80));
        map.MapWrite(0x7b80, 0x7b9f, (address, _, value) =>
        {
            Sound.WriteControl(address - 0x7b80, value);
            UpdateSoundIdle();
        });
        map.MapRead(0x7c00, 0x7dff, address => Sound.ReadRegister(address - 0x7c00));
        map.MapWrite(0x7c00, 0x7dff, (address, _, value) =>
        {
            Sound.WriteRegister(address - 0x7c00, value);
            UpdateSoundIdle();
            AudioWrites++;
        });
        map.MapRead(0x7e00, 0x7fff, address => Sound.ReadPhaseRegister(address - 0x7e00));
        map.MapWrite(0x7e00, 0x7fff, (address, _, value) =>
        {
            Sound.WritePhaseRegister(address - 0x7e00, value);
            UpdateSoundIdle();
        });
    }

    /// <summary>
    /// Tells compiled code whether the sound channel status reads zero. Called
    /// by everything that can start a channel, sound register writes, reset and
    /// restore, and when a run starts, as callers may have used <see cref="Sound"/>
    /// directly; time only stops channels.
    /// </summary>
    private void UpdateSoundIdle()
    {
        Bus.IdleReadsZero = Sound.ReadControl(SoundStatusOffset) == 0;
    }

    /// <summary>System control, interrupt status, DAC, ADC, RTC and miscellaneous registers.</summary>
    private void MapSystemRegisters(RegisterMap map)
    {
        map.MapRead(0x70e0, ReadRandom);
        map.MapRead(0x7802, _ => PowerKeyPressed ? (ushort)1 : (ushort)0);
        map.MapRead(0x780f, static _ => 2);
        map.MapRead(0x7818, static _ => 0);
        map.MapRead(0x7840, static _ => 0);
        map.MapRead(0x7819, address => (ushort)(_memory[address] & ~2));
        map.MapRead(0x79f4, static _ => 1);
        map.MapRead(0x79b4, _ => ReadMicrophone());

        map.MapWrite(0x7807, (_, _, _) => OnCpuClockWritten());
        map.MapWrite(0x7817, (_, _, _) => OnCpuClockWritten());
        map.MapWrite(0x7809, WriteSystemControl);
        map.MapWrite(0x780c, WriteWaitControl);
        map.MapWrite(0x780d, WriteSleepControl);

        // Interrupt status: reads combine flags held by their sources;
        // writing one clears the corresponding flag.
        map.MapRead(0x78a0, ReadDacInterruptStatus);
        map.MapWrite(0x78a0, (address, old, value) =>
        {
            _memory[address] = (ushort)(old & 3 & ~value);
            UpdateInterrupts();
        });
        map.MapRead(0x78a1, ReadTimebaseInterruptStatus);
        map.MapRead(0x78a2, ReadTimerInterruptStatus);
        // P_INT_Priority1-3: which sources raise the FIQ instead of their IRQ.
        map.MapWrite(0x78a3, 0x78a5, (address, _, value) =>
        {
            _memory[address] = value;
            UpdateInterrupts();
        });
        map.MapWrite(0x78a6, (_, _, _) => UpdateInterrupts());
        map.MapWrite(0x78ab, 0x78ae, ClearWrittenBits);
        map.MapWrite(0x7063, (address, old, value) =>
        {
            ClearWrittenBits(address, old, value);
            UpdateInterrupts();
        });
        map.MapWrite(0x79b3, (address, old, value) =>
        {
            _memory[address] = (ushort)((old & 0xb01f) | (value & 0x4fe0));
            if ((value & 0x8000) != 0)
            {
                _memory[address] &= 0x7fff;
            }
            UpdateInterrupts();
        });

        // DAC channels: control, data FIFO and FIFO status.
        foreach (uint channel in new uint[] { 0x78f0, 0x78f8 })
        {
            map.MapWrite(channel, (address, _, value) =>
            {
                _memory[address] = (ushort)(value & 0x7fff);
                UpdateInterrupts();
            });
            map.MapRead(channel + 1, static _ => 0xffff);
            map.MapWrite(channel + 1, WriteDacData);
            map.MapRead(channel + 2, ReadDacStatus);
            map.MapWrite(channel + 2, (address, _, value) =>
            {
                if ((value & 0x100) != 0)
                {
                    _dacFifos[(address - 0x78f2) / 8].Clear();
                }
            });
        }

        map.MapWrite(0x79a1, WriteAdcControl);
        map.MapWrite(RtcRequest, (_, _, value) =>
        {
            byte? result = Rtc.Request(value, (byte)_memory[0x79f1], (byte)_memory[0x79f2]);
            if (result.HasValue)
            {
                _memory[0x79f5] = result.Value;
            }
            if ((value & 1) != 0)
            {
                // A write can set the counter or alarm, or acknowledge flags.
                UpdateInterrupts();
                ScheduleNextEvent();
            }
        });
        map.MapWrite(0x7af0, (address, _, value) => _memory[address] = (ushort)((value >> 8) | (value << 8)));
    }

    private ushort ReadRandom(uint address)
    {
        _rng ^= _rng << 13;
        _rng ^= _rng >> 17;
        _rng ^= _rng << 5;
        return (ushort)(_rng & 0x7fff);
    }

    private void WriteSystemControl(uint address, ushort old, ushort value)
    {
        if ((old & 0x4000) != 0 && (value & 0x4000) == 0)
        {
            Waiting = false;
            Sleeping = true;
            Array.Clear(_dac);
        }
    }

    private void WriteWaitControl(uint address, ushort old, ushort value)
    {
        if (value == 0x5005 && !Sleeping)
        {
            Waiting = true;
        }
    }

    private void WriteSleepControl(uint address, ushort old, ushort value)
    {
        if (value == 0x500a)
        {
            Waiting = false;
            Sleeping = true;
            Array.Clear(_dac);
        }
    }

    /// <summary>Acknowledge-style registers: writing a one clears that bit.</summary>
    private void ClearWrittenBits(uint address, ushort old, ushort value)
    {
        _memory[address] = (ushort)(old & ~value);
    }

    private ushort ReadDacInterruptStatus(uint address)
    {
        ushort value = (ushort)(_memory[0x78a0] & 3);
        for (int channel = 0; channel < 2; channel++)
        {
            if ((_memory[0x78f0 + channel * 8] & 0x8000) != 0)
            {
                value |= (ushort)(0x10 << channel);
            }
        }
        return value;
    }

    private ushort ReadTimebaseInterruptStatus(uint address)
    {
        ushort value = (ushort)((_memory[0x79b3] >> 15) & 1);
        if (_memory[0x7ac5] != 0)
        {
            value |= 0x80;
        }
        for (int timer = 0; timer < 3; timer++)
        {
            if ((_memory[0x78b0 + timer] & 0x8000) != 0)
            {
                value |= (ushort)(0x100 << timer);
            }
        }
        return value;
    }

    private ushort ReadTimerInterruptStatus(uint address)
    {
        ushort value = 0;
        for (int timer = 0; timer < 8; timer++)
        {
            if ((_memory[TimerBase(timer)] & 0x8000) != 0)
            {
                value |= (ushort)(0x100 << timer);
            }
        }
        return value;
    }

    private void WriteDacData(uint address, ushort old, ushort value)
    {
        Queue<ushort> fifo = _dacFifos[(address - 0x78f1) / 8];
        if (fifo.Count < 16)
        {
            fifo.Enqueue(value);
        }
        AudioWrites++;
    }

    private ushort ReadDacStatus(uint address)
    {
        // Overflows that only play a value are no edges: count them first.
        CatchUpPeripherals();
        int count = _dacFifos[(address - 0x78f2) / 8].Count;
        ushort value = (ushort)((_memory[address] & 0xfff0) | (count & 15));
        if (count == 16)
        {
            value |= 0x8000;
        }
        return value;
    }

    private void WriteAdcControl(uint address, ushort old, ushort value)
    {
        _memory[address] = (ushort)(value & ~0x8070);
        if ((value & 0x40) != 0)
        {
            _memory[address] |= 0x8080;
            _memory[0x79a2] = ConvertAdc(value & 7);
        }
    }
}
