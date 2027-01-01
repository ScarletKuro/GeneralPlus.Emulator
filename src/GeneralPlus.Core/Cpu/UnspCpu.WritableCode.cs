// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.CompilerServices;

namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Blocks decoded from memory that firmware can write. One bit per word marks
/// what decoding read, so data next to code does not matter; a changed marked
/// word discards the blocks, as a flash write to decoded code does.
/// </summary>
/// <remarks>
/// Writes to internal RAM bypass the bus (<see cref="WriteMemory"/>), except below the end of
/// the code decoded there. Unless the program runs from internal RAM altogether, only the
/// first words are decoded, where firmware keeps routines it calls often: further up, the
/// stack and variables below the code would lose their direct writes. Code elsewhere in RAM
/// runs one instruction at a time.
/// </remarks>
public sealed partial class UnspCpu
{
    private const int CodeWordShift = 6;
    // Code decoded from internal RAM lies below this address.
    private uint _ramCodeEnd = DirectPageSize;

    // Null where code is read-only (directly mapped flash tracks sectors instead).
    private ulong[]? _decodedCodeWords;
    // No address reaches it on chips that map no external memory.
    private uint _externalStart = uint.MaxValue;
    private uint _externalWords;
    // RAM writes from here on bypass the bus: one past the last word decoded from internal RAM.
    private uint _directWriteStart;

    /// <summary>
    /// Map RAM words for direct access and decode blocks from the rest of the
    /// memory, which the owner's bus writes. The owner must report every other
    /// change with <see cref="OnCodeMemoryChanged(uint)"/>.
    /// </summary>
    /// <param name="memory">All memory, banks included.</param>
    /// <param name="windowStart">From here on, addresses show the bank chosen with <see cref="SelectCodeBank"/>, at first the memory at the same place.</param>
    /// <param name="externalStart">The first word of external memory, which has no access side effects.</param>
    /// <param name="externalWords">The words of external memory; the window shows zeros elsewhere.</param>
    internal void MapWritableCode(ushort[] memory, uint windowStart, uint externalStart, uint externalWords)
    {
        MapDirectMemory(memory, []);
        _decodedCodeWords = new ulong[memory.Length >> CodeWordShift];
        _codeWindowStart = windowStart;
        _externalStart = externalStart;
        _externalWords = externalWords;
        _codeBank = new CodeBank(0, _blockCache, _olderBlocks);
        _codeBanks.Add(_codeBank);
    }

    /// <summary>The program runs from internal RAM: decode blocks from all of it.</summary>
    internal void DecodeAllRam()
    {
        _ramCodeEnd = Layout.RamEnd;
        InvalidateDecodedBlocks();
    }

    /// <summary>The board has another amount of external memory.</summary>
    internal void SetExternalWords(uint words) => _externalWords = words;

    /// <summary>A memory word changed: forget decoded blocks if any was decoded from it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void OnCodeMemoryChanged(uint address)
    {
        if (_decodedCodeWords is { } words && ((words[address >> CodeWordShift] >> (int)address) & 1) != 0)
        {
            InvalidateDecodedBlocks();
        }
    }

    /// <summary>
    /// A range of memory words changed, as <see cref="OnCodeMemoryChanged(uint)"/>; words
    /// beyond the memory hold no code.
    /// </summary>
    internal void OnCodeMemoryChanged(uint address, uint count)
    {
        if (_decodedCodeWords is not { } words)
        {
            return;
        }
        uint end = Math.Min(address + count, (uint)words.Length << CodeWordShift);
        if (address >= end)
        {
            return;
        }
        int first = (int)(address >> CodeWordShift);
        int last = (int)((end - 1) >> CodeWordShift);
        ulong firstMask = ulong.MaxValue << (int)address;
        ulong lastMask = ulong.MaxValue >> (int)(63 - ((end - 1) & 63));
        bool decoded = first == last
            ? (words[first] & firstMask & lastMask) != 0
            : (words[first] & firstMask) != 0 || (words[last] & lastMask) != 0
                || words.AsSpan(first + 1, last - first - 1).ContainsAnyExcept(0UL);
        if (decoded)
        {
            InvalidateDecodedBlocks();
        }
    }
}
