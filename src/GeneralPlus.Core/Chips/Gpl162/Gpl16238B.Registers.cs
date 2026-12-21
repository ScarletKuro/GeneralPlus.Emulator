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
public sealed partial class Gpl16238B
{
    private readonly RegisterMap _registers = new();

    private void DeclareRegisters()
    {
        _registers.Declare(RegisterMap.First, 0x72ff, RegisterTiming.None);
        _registers.Declare(0x7800, RegisterMap.Last, RegisterTiming.None);
        MapVideoRegisters(_registers);
        MapSystemRegisters(_registers);
        MapNandRegisters(_registers);
        MapGpioRegisters(_registers);
        MapTimerRegisters(_registers);
        _dma.MapRegisters(_registers);
    }

    private ushort ReadRegister(uint address)
    {
        LastRegisterRead = address;
        ref readonly RegisterMap.Entry register = ref _registers[address];
        if ((register.Timing & RegisterTiming.ReadsCurrentTime) != 0)
        {
            AdvanceTimers();
        }
        return register.Reader is { } reader ? reader(address) : _memory[address];
    }

    private void WriteRegister(uint address, ushort value)
    {
        ref readonly RegisterMap.Entry register = ref _registers[address];
        if ((register.Timing & RegisterTiming.WriteCompletesElapsedTime) != 0)
        {
            AdvanceTimers();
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
        map.MapWrite(0x780c, (_, _, _) => NoteUnmodelled("CPU WAIT"));
        map.MapWrite(0x780d, (_, _, _) => NoteUnmodelled("CPU HALT"));
        map.MapWrite(0x780e, (_, _, _) => NoteUnmodelled("CPU SLEEP"));
        // DAC channels A and B: their control words are kept, but nothing plays.
        map.MapWrite(0x78f0, NoteDacOutput);
        map.MapWrite(0x78f8, NoteDacOutput);
    }

    private void NoteDacOutput(uint address, ushort old, ushort value)
    {
        if ((value & 0x2000) != 0)
        {
            NoteUnmodelled($"DAC channel {(address == 0x78f0 ? 'A' : 'B')} output");
        }
    }

    private void MapNandRegisters(RegisterMap map)
    {
        map.MapRead(0x7850, address => (ushort)(_memory[address] | 0x8000)); // Always ready.
        map.MapWrite(0x7851, (_, _, value) => _nand.Command((byte)value));
        map.MapWrite(0x7853, (_, _, value) => _nand.Address((uint)value << 16 | _memory[0x7852]));
        map.MapRead(0x7854, _ =>
        {
            NandReads++;
            return _nand.Read();
        });
    }
}
