// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Dma;

namespace GeneralPlus.Core.Chips.Gpl162;

public sealed partial class Gpl162xx
{
    private const uint NandData = 0x7854;
    private const ushort TransferForms = 0x30f0;
    // Pairs of bytes from an address that stays, to words at addresses that rise.
    private const ushort PackedPortToMemory = 0x1080;

    /// <summary>
    /// Copies a block from the NAND data register to external memory in one step, with the outcome of
    /// reading the register byte by byte. Firmware loads megabytes this way when a scene changes.
    /// </summary>
    /// <returns>False for any other transfer, and while something observes the register reads or the DMA.</returns>
    private bool TryCopyFromNand(ushort mode, DmaBlock block)
    {
        uint words = DmaController.CountsWrites(mode) ? block.Length : (block.Length + 1) / 2;
        if (block.Source != NandData || (mode & TransferForms) != PackedPortToMemory
            || _nand is null || _readOnlyExternal || _accessObserver is not null || RegisterAccessed is not null || _dma.Accessed is not null
            || words == 0 || !IsExternal(block.Destination) || !IsExternal(block.Destination + words - 1))
        {
            return false;
        }
        _nand.ReadWords(_memory.AsSpan((int)block.Destination, (int)words));
        NandReads += words * 2;
        Cpu.OnCodeMemoryChanged(block.Destination, words);
        return true;
    }
}
