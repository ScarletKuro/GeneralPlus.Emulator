// SPDX-License-Identifier: GPL-2.0-or-later
// Register layout and behavior derived from MAME generalplus_gpl162xx_soc.cpp and
// generalplus_gpl162xx_b_soc.cpp, BSD-3-Clause, copyright David Haywood.
using System.Buffers.Binary;
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Chips.Gpl162;

/// <summary>
/// The chip's hardware registers: their timing and their handlers. Registers
/// without a handler hold the last written word.
/// </summary>
public sealed partial class Gpl162xx
{
    private const uint DmaInterruptStatus = 0x7abf;
    private readonly RegisterMap _registers = new();

    /// <summary>The hardware registers the chip declares.</summary>
    public RegisterMap Registers => _registers;

    private void DeclareRegisters()
    {
        _registers.Declare(RegisterMap.First, 0x72ff, RegisterTiming.None);
        _registers.Declare(0x7800, RegisterMap.Last, RegisterTiming.None);
        MapVideoRegisters(_registers);
        MapSystemRegisters(_registers);
        MapNandRegisters(_registers);
        MapGpioRegisters(_registers);
        MapTimerRegisters(_registers);
        MapInterruptRegisters(_registers);
        MapExternalInterrupt(_registers);
        MapSoundRegisters(_registers);
        MapSpiRegisters(_registers);
        const RegisterTiming dmaTiming = RegisterTiming.WriteCompletesElapsedTime | RegisterTiming.WriteMovesEdges;
        _registers.Declare(0x7a80, 0x7a9f, dmaTiming);
        _registers.Declare(DmaInterruptStatus, DmaInterruptStatus, dmaTiming | RegisterTiming.ReadsCurrentTime);
        _dma.MapRegisters(_registers);
    }

    private ushort ReadRegister(uint address)
    {
        ref readonly RegisterMap.Entry register = ref _registers[address];
        if ((register.Timing & RegisterTiming.ReadsCurrentTime) != 0)
        {
            AdvancePeripherals();
        }
        ushort value = register.Reader is { } reader ? reader(address) : _memory[address];
        RegisterAccessed?.Invoke(address, value, false);
        return value;
    }

    private void WriteRegister(uint address, ushort value)
    {
        RegisterAccessed?.Invoke(address, value, true);
        ref readonly RegisterMap.Entry register = ref _registers[address];
        if ((register.Timing & RegisterTiming.WriteCompletesElapsedTime) != 0)
        {
            AdvancePeripherals();
        }
        ushort old = _memory[address];
        _memory[address] = value;
        register.Writer?.Invoke(address, old, value);
        if ((register.Timing & RegisterTiming.WriteMovesEdges) != 0)
        {
            ReevaluateEdges();
        }
    }

    private void MapSystemRegisters(RegisterMap map)
    {
        map.MapRead(0x780f, static _ => 2); // Running from the PLL.
        map.MapRead(0x7819, address => (ushort)(_memory[address] & ~2)); // Cache flush completes at once.
        map.MapRead(0x7af0, address => BinaryPrimitives.ReverseEndianness(_memory[address]));
        map.MapWrite(AddressControl, (_, _, _) => UpdateRomBlocks());
        if (_externalRamWords != 0)
        {
            map.MapWrite(RomSelect, (_, _, _) => MapExternalRam());
        }
        map.MapWrite(BankSwitch, (_, _, _) => SelectCodeBank());
        // The analog converter is not modelled: it always finds a charged battery, which firmware
        // scales to 0–6.6 V. Zero would make it ask for new ones.
        map.MapRead(0x7962, static _ => 0xc000);
        MapWaitRegister(map);
        map.MapWrite(0x780d, (_, _, _) => NoteUnmodelled("CPU HALT"));
        MapSleepRegister(map);
    }

    private void MapNandRegisters(RegisterMap map)
    {
        map.MapRead(0x7850, address => (ushort)(_memory[address] | 0x8000)); // Always ready.
        map.MapWrite(0x7851, (_, _, value) => _nand?.Command((byte)value));
        map.MapWrite(0x7853, (_, _, value) => _nand?.Address(((uint)value << 16) | _memory[0x7852]));
        map.MapRead(0x7854, _ =>
        {
            NandReads++;
            return _nand?.Read() ?? (ushort)0xffff;
        });
    }
}
