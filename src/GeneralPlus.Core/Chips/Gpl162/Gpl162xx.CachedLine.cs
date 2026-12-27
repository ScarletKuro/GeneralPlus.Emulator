// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl162;

// Code in the ROM can move the ROM away under itself: the CPU goes on from its instruction
// cache. Firmware that returns to a menu this way jumps there a few words after the write,
// in the same line of eight words or in the next. So the line and the one read ahead are kept
// until the CPU leaves them. That is inferred from such firmware; the rest of the cache is
// not modelled, and code elsewhere is fetched anew.
public sealed partial class Gpl162xx
{
    private const int CacheLineWords = 8;
    private const int CachedWords = 2 * CacheLineWords;

    private readonly ushort[] _cachedLine = new ushort[CachedWords];
    // The address of the lines memory still shows as they were, or zero.
    private uint _cachedLineStart;
    // The blocks shown before the code moved the ROM, until the next instruction's address is known.
    private int[]? _blocksBeforeMove;

    /// <summary>Notes that an instruction is about to move the ROM; what follows it comes from the cache.</summary>
    private void KeepCachedLine()
    {
        if (Cpu.ExecutingInstruction && _cachedLineStart == 0)
        {
            _blocksBeforeMove ??= [.. _romBlocks];
            Cpu.EventCycleBudget = Cpu.PendingCycles;
        }
    }

    /// <summary>The CPU is asked after every instruction while a line is kept.</summary>
    private long NextCachedLineCheck()
        => _cachedLineStart != 0 || _blocksBeforeMove is not null ? Cpu.PendingCycles + 1 : long.MaxValue;

    private void AdvanceCachedLine()
    {
        if (_blocksBeforeMove is { } blocks)
        {
            _blocksBeforeMove = null;
            uint line = LineOf(Cpu.ProgramCounter);
            ReadOnlySpan<ushort> words = RomLine(blocks, line);
            if (!words.IsEmpty)
            {
                words.CopyTo(_cachedLine);
                _cachedLineStart = line;
                ShowCachedLine();
            }
        }
        else if (_cachedLineStart != 0 && (Cpu.State.Irq | Cpu.State.Fiq) == 0
            && Cpu.ProgramCounter - _cachedLineStart >= CachedWords)
        {
            RomLine(_romBlocks, _cachedLineStart).CopyTo(_memory.AsSpan((int)_cachedLineStart));
            _cachedLineStart = 0;
            Cpu.InvalidateDecodedBlocks();
        }
    }

    private static uint LineOf(uint address) => address & ~(CacheLineWords - 1u);

    /// <summary>Puts the kept lines over what memory shows now.</summary>
    private void ShowCachedLine()
    {
        if (_cachedLineStart != 0)
        {
            int count = RomLine(_romBlocks, _cachedLineStart).Length;
            _cachedLine.AsSpan(0, count).CopyTo(_memory.AsSpan((int)_cachedLineStart));
            Cpu.InvalidateDecodedBlocks();
        }
    }

    /// <summary>
    /// A line of the ROM and the next as an arrangement of blocks shows them; only the first at the
    /// end of a block, and nothing outside the ROM and in the bank window.
    /// </summary>
    private ReadOnlySpan<ushort> RomLine(int[] blocks, uint address)
    {
        if (address is >= RomMirrorStart and < RomMirrorEnd)
        {
            int count = Math.Min(CachedWords, (int)(RomMirrorEnd - address));
            return RomWords(blocks[0] * RomBlockWords + (int)address, count);
        }
        if (address < ExternalStart || address >= BankWindowStart)
        {
            return [];
        }
        int offset = (int)(address - ExternalStart);
        int block = offset / RomBlockWords;
        int start = offset % RomBlockWords;
        return block < blocks.Length
            ? RomWords(blocks[block] * RomBlockWords + start, Math.Min(CachedWords, RomBlockWords - start))
            : [];
    }

    private void ArchiveCachedLine(SessionArchive archive)
    {
        if (_romBlocks.Length == 0)
        {
            return;
        }
        archive.Values(_cachedLine);
        uint line = LineOf((uint)archive.I32((int)_cachedLineStart));
        if (archive.Reading)
        {
            _blocksBeforeMove = null;
            _cachedLineStart = RomLine(_romBlocks, line).IsEmpty ? 0 : line;
        }
    }
}
