// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.CompilerServices;

namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Blocks decoded from memory that firmware can write. One bit per word marks
/// what decoding read, so data next to code does not matter; a changed marked
/// word discards the blocks, as a flash write to decoded code does.
/// </summary>
/// <remarks>
/// Internal RAM is excluded: its writes bypass the bus (<see cref="WriteMemory"/>),
/// and code there runs one instruction at a time.
/// </remarks>
public sealed partial class UnspCpu
{
    private const int CodeWordShift = 6;

    // Null where code is read-only (directly mapped flash tracks sectors instead).
    private ulong[]? _decodedCodeWords;

    /// <summary>
    /// Map RAM words for direct access and decode blocks from the rest of the
    /// memory, which the owner's bus writes. The owner must report every other
    /// change with <see cref="OnCodeMemoryChanged(uint)"/>.
    /// </summary>
    internal void MapWritableCode(ushort[] memory)
    {
        MapDirectMemory(memory, []);
        _decodedCodeWords = new ulong[(ProgramCounterMask + 1) >> CodeWordShift];
    }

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
    /// beyond the CPU's address space hold no code.
    /// </summary>
    internal void OnCodeMemoryChanged(uint address, uint count)
    {
        uint end = Math.Min(address + count, ProgramCounterMask + 1);
        if (_decodedCodeWords is not { } words || address >= end)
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
