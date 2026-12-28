// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Blocks decoded from a window that shows one bank of a larger memory at a time. Every bank
/// keeps its own block cache, so firmware that switches banks to read data finds its code
/// still decoded when it switches back. Banks without memory show the same nothing and share one.
/// A bank with compiled blocks also has its own chain table, as generated code finds blocks by address.
/// </summary>
public sealed partial class UnspCpu
{
    private const uint EmptyBank = uint.MaxValue;
    private readonly List<CodeBank> _codeBanks = [];
    // The bank the window shows; null on chips without a window.
    private CodeBank? _codeBank;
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
        bool empty = offset + _codeWindowStart >= _externalStart + _externalWords;
        uint key = empty ? EmptyBank : offset;
        CodeBank? bank = _codeBanks.Find(known => known.Offset == key);
        if (bank is null)
        {
            bank = new CodeBank(key, new DecodedBlock?[BlockCacheSets], new DecodedBlock?[BlockCacheSets]);
            _codeBanks.Add(bank);
        }
        _codeWindowOffset = offset;
        _codeBank = bank;
        _blockCache = bank.Recent;
        _olderBlocks = bank.Older;
        SelectChainTable();
        // A block running from the window continues in the other bank.
        _busAccess = true;
        _leaveBlock = true;
    }

    /// <summary>The word of memory behind an address of code.</summary>
    private uint CodeWord(uint address) => address >= _codeWindowStart ? address + _codeWindowOffset : address;

    /// <summary>The blocks of one bank.</summary>
    private sealed class CodeBank(uint offset, DecodedBlock?[] recent, DecodedBlock?[] older)
    {
        public uint Offset { get; } = offset;

        public DecodedBlock?[] Recent { get; } = recent;

        public DecodedBlock?[] Older { get; } = older;

        /// <summary>The bank's compiled blocks and those outside the window; null until the bank has any of its own.</summary>
        public byte[]? ChainTable { get; set; }
    }
}
