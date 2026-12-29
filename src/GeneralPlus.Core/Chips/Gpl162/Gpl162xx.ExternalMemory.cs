// SPDX-License-Identifier: GPL-2.0-or-later
// Bank switching from MAME generalplus_gpl162xx_soc.cpp, BSD-3-Clause, copyright
// David Haywood; firmware's own address arithmetic agrees.
using GeneralPlus.Core.Cpu;

namespace GeneralPlus.Core.Chips.Gpl162;

/// <summary>
/// Memory on the chip's external bus. DMA, video and sound address it physically.
/// The CPU's 22-bit addresses reach its start directly and the rest through a
/// window of 2M words, whose bank register selects what it shows. Bank 1, the
/// reset value, continues where the direct part ends.
/// </summary>
public sealed partial class Gpl162xx
{
    private const uint ExternalStart = 0x20000;
    // The model's end of external memory: 8 MiB of ROM, or the RAM firmware puts its frame buffers in.
    private const uint ExternalEnd = 0x440000;
    // A power of two beyond it, as the renderer needs; the words after the end stay zero.
    private const uint MemoryWords = 0x800000;
    // The same for ROMs in parts, which can have 16 MiB each, and for boards with RAM next to the ROM.
    private const uint LargeMemoryWords = 0x1000000;
    private const uint BankWindowStart = 0x200000;
    private const uint BankSwitch = 0x7810;
    private const ushort BankMask = 0x3f;
    private const ushort DirectBank = 1;

    // External memory and its mirror hold a ROM: writes have no effect.
    private readonly bool _readOnlyExternal;

    private uint _externalWords = ExternalEnd - ExternalStart;

    // The CPU reads external memory directly and has to know where it ends.
    private void SetExternalWords(uint words)
    {
        _externalWords = words;
        Cpu.SetExternalWords(words);
    }

    private bool UsesOtherBank(uint address)
        => address >= BankWindowStart && (_memory[BankSwitch] & BankMask) != DirectBank;

    /// <summary>The physical address the bank window shows at a CPU address.</summary>
    private uint BankedAddress(uint address)
        => address - BankWindowStart + (uint)(_memory[BankSwitch] & BankMask) * BankWindowStart;

    // The CPU decodes code in the window once per bank.
    private void SelectCodeBank() => Cpu.SelectCodeBank(unchecked(BankedAddress(BankWindowStart) - BankWindowStart));

    private bool IsExternal(uint physical) => physical >= ExternalStart && physical < ExternalStart + _externalWords;

    /// <summary>Reads through the window while it does not show the memory that follows the direct part.</summary>
    private ushort ReadBanked(uint address)
    {
        _loops.NoteBankedAccess();
        return PeekBanked(address);
    }

    private ushort PeekBanked(uint address)
    {
        uint physical = BankedAddress(address);
        return IsExternal(physical) ? _memory[physical] : (ushort)0;
    }

    private void WriteBanked(uint address, ushort value)
    {
        _loops.NoteBankedAccess();
        uint physical = BankedAddress(address);
        if (IsExternal(physical))
        {
            StoreMemory(physical, value);
        }
    }

    /// <summary>Stores a word outside the registers, unless it belongs to a ROM.</summary>
    private void StoreMemory(uint physical, ushort value)
    {
        if (_memory[physical] == value || (_readOnlyExternal && physical >= RomMirrorStart && !IsExternalRam(physical)))
        {
            return;
        }
        _memory[physical] = value;
        Cpu.OnCodeMemoryChanged(physical);
    }

    private ushort ReadForDma(uint address)
    {
        if (_flash is not null && address == SpiReceiveData && _flashAddressed)
        {
            return _flash.Programming ? (ushort)0 : _flash.Transfer(0);
        }
        return IsExternal(address) ? _memory[address] : Read(address & UnspCpu.ProgramCounterMask);
    }

    private void WriteForDma(uint address, ushort value)
    {
        // Paired DMA channels run one after the other here. Clock a flash read on the
        // receiving channel, so the dummy transmit burst cannot overflow the FIFO.
        if (_flash is not null && address == SpiTransmitData && _flashAddressed)
        {
            if (_flash.Programming)
            {
                _flash.Transfer((byte)value);
            }
            return;
        }
        if (IsExternal(address))
        {
            StoreMemory(address, value);
        }
        else
        {
            Write(address & UnspCpu.ProgramCounterMask, value);
        }
    }
}
