// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Blocks decoded from a window that shows one bank of a larger memory at a time. Every bank
/// keeps its own block cache, so firmware that switches banks to read data finds its code
/// still decoded when it switches back. Banks without memory show the same nothing and share one.
/// </summary>
public sealed partial class UnspCpu
{
    private const uint EmptyBank = uint.MaxValue;
    private readonly List<(uint Offset, DecodedBlock?[] Recent, DecodedBlock?[] Older)> _codeBanks = [];
    // No address reaches it on chips without a window.
    private uint _codeWindowStart = uint.MaxValue;
    // Added to an address in the window, it gives the word of memory shown there.
    private uint _codeWindowOffset;

    /// <summary>The window shows another bank: use the blocks decoded from it.</summary>
    /// <param name="offset">What to add to an address in the window for the word of memory it shows.</param>
    internal void SelectCodeBank(uint offset)
    {
        if (offset == _codeWindowOffset)
        {
            return;
        }
        bool empty = _decodedCodeWords is { } words && offset + _codeWindowStart >= (uint)words.Length << CodeWordShift;
        uint key = empty ? EmptyBank : offset;
        int bank = _codeBanks.FindIndex(known => known.Offset == key);
        if (bank < 0)
        {
            bank = _codeBanks.Count;
            _codeBanks.Add((key, new DecodedBlock?[BlockCacheSets], new DecodedBlock?[BlockCacheSets]));
        }
        _codeWindowOffset = offset;
        (_, _blockCache, _olderBlocks) = _codeBanks[bank];
        // A block running from the window continues in the other bank.
        _busAccess = true;
        _leaveBlock = true;
    }

    /// <summary>The word of memory behind an address of code.</summary>
    private uint CodeWord(uint address) => address >= _codeWindowStart ? address + _codeWindowOffset : address;
}
