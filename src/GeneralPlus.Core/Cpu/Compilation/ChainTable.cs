// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu.Compilation;

/// <summary>
/// Layout of a CPU's chain table: its compiled blocks by start address, so
/// generated code can continue into the next block without returning, where
/// the run loop would do nothing in between. Entries are
/// <see cref="EntrySize"/> bytes, indexed by <see cref="Index"/> of the
/// address and the table's mask; a slot holds one block, later ones replace
/// it, and the CPU clears a block's slot before its function is released.
/// </summary>
/// <remarks>
/// Stall masks come from the CPU's timing model: a block's first instruction
/// stalls a cycle when <c>(previous &amp; FirstPreviousStalls) | (older &amp;
/// FirstOlderStalls)</c> is not zero and a second cycle when <c>previous &amp;
/// FirstMultiplyStalls</c> is not zero; its second instruction likewise with
/// the first instruction's hazards as previous and the hazards before the
/// block as older, or none when the first instruction flushes.
/// </remarks>
public static class ChainTable
{
    /// <summary>The block's start address; <see cref="Empty"/> when the slot is free.</summary>
    public const uint Start = 0;
    /// <summary>The compiled function's handle.</summary>
    public const uint Function = 4;
    /// <summary>The block's number, which generated code reports in <see cref="CompiledContext.CurrentBlock"/>.</summary>
    public const uint Block = 8;
    /// <summary>The most cycles the block can take: chaining requires pending cycles plus this below the event budget.</summary>
    public const uint MaximumCycles = 12;
    /// <summary>Hazards of the previous instruction that stall the first instruction.</summary>
    public const uint FirstPreviousStalls = 16;
    /// <summary>Hazards of the instruction before that which stall the first instruction.</summary>
    public const uint FirstOlderStalls = 20;
    /// <summary>Of <see cref="FirstPreviousStalls"/>, the multiplier hazards, which stall a second cycle.</summary>
    public const uint FirstMultiplyStalls = 24;
    /// <summary>Hazards the first instruction leaves.</summary>
    public const uint FirstHazards = 28;
    /// <summary>Hazards of the previous instruction that stall the second instruction; 0 without one.</summary>
    public const uint SecondPreviousStalls = 32;
    /// <summary>Hazards of the instruction before that which stall the second instruction.</summary>
    public const uint SecondOlderStalls = 36;
    /// <summary>Of <see cref="SecondPreviousStalls"/>, the multiplier hazards.</summary>
    public const uint SecondMultiplyStalls = 40;
    /// <summary><see cref="FlagRom"/> and <see cref="FlagFirstFlushes"/>.</summary>
    public const uint Flags = 44;

    /// <summary>Bytes of one entry.</summary>
    public const int EntrySize = 48;
    /// <summary>Entries of a table.</summary>
    public const int Entries = 4096;
    /// <summary><see cref="Start"/> of a free slot: no block starts there.</summary>
    public const uint Empty = uint.MaxValue;
    /// <summary>The block is game code: its instructions count as ROM instructions.</summary>
    public const int FlagRom = 1;
    /// <summary>The first instruction empties the pipeline: the second sees no older hazards.</summary>
    public const int FlagFirstFlushes = 2;

    /// <summary>The entry index of a block starting at <paramref name="start"/>, before masking.</summary>
    public static uint Index(uint start)
    {
        return start ^ (start >> 11);
    }
}
