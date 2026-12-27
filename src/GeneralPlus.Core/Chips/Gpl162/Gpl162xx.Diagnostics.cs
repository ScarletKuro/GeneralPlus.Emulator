// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Peripherals.Dma;

namespace GeneralPlus.Core.Chips.Gpl162;

// Views for diagnostics: reading them has no effect on the machine.
public sealed partial class Gpl162xx
{
    /// <summary>Optional observer of hardware register accesses by CPU and DMA: word address, value and write flag.</summary>
    public Action<uint, ushort, bool>? RegisterAccessed { get; set; }

    /// <summary>Optional observer of the words DMA and sprite copies move; it must not change the machine.</summary>
    public Action<DmaWord>? DmaMoved
    {
        get => _dma.Moved;
        set => _dma.Moved = value;
    }

    /// <summary>The CPU address that now shows a word DMA addresses, or null while the bank window shows other memory.</summary>
    public uint? CpuAddress(uint dmaAddress)
    {
        if (!IsExternal(dmaAddress))
        {
            return dmaAddress & UnspCpu.ProgramCounterMask;
        }
        if (dmaAddress < BankWindowStart)
        {
            return dmaAddress;
        }
        uint offset = unchecked(dmaAddress - (uint)(_memory[BankSwitch] & BankMask) * BankWindowStart);
        return offset < BankWindowStart ? BankWindowStart + offset : null;
    }

    /// <summary>All memory words; hardware registers hold their last stored word.</summary>
    public ReadOnlySpan<ushort> Memory => _memory;

    /// <summary>All palette banks.</summary>
    public ReadOnlySpan<ushort> Palette => _palette;

    /// <summary>All sprite banks.</summary>
    public ReadOnlySpan<ushort> Sprites => _sprites;

    /// <summary>The connected serial EEPROM, or null.</summary>
    public SerialEeprom? Eeprom => _eeprom;

    /// <summary>The NAND's last command and the page and column it reads next.</summary>
    public (byte Command, int Page, int Column) NandPosition => _nand?.Position ?? default;

    /// <inheritdoc/>
    public ushort Peek(uint address)
    {
        address &= UnspCpu.ProgramCounterMask;
        return address switch
        {
            >= LineTables and <= LineTablesEnd => ReadLineTables(address),
            >= 0x7300 and < 0x7400 => _palette[PaletteIndex(address)],
            >= 0x7400 and < 0x7800 => _sprites[SpriteIndex(address)],
            _ => UsesOtherBank(address) ? PeekBanked(address) : _memory[address]
        };
    }
}
