// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using GeneralPlus.Core.Cpu.Compilation;

namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Chaining (docs/RECOMPILER.md): compiled blocks by number and by start
/// address, so generated code continues into the next compiled block itself
/// where the run loop would only have started it, and C# learns from the
/// block number where a chain ended.
/// </summary>
public sealed partial class UnspCpu
{
    // Compiled blocks by number; numbers of released blocks are reused.
    private readonly List<DecodedBlock?> _compiledByNumber = [];
    private readonly Stack<int> _freeBlockNumbers = new();
    // Pinned, so generated code reads them by address: allocated with the first compiled block.
    // This table has the blocks outside the banked window; a bank with compiled blocks has its own.
    private byte[]? _chainTable;
    // The context block of this CPU's compiled calls, then their queued-write buffer.
    private byte[]? _compiledContext;

    private unsafe byte* CompiledContextAddress => (byte*)Unsafe.AsPointer(ref MemoryMarshal.GetArrayDataReference(_compiledContext!));

    /// <summary>
    /// Allocates the chain table and the context block, and writes the context
    /// slots that hold for the CPU's lifetime: addresses of its pinned tables,
    /// masks and the queue.
    /// </summary>
    private unsafe void EnsureCompiledMemory()
    {
        if (_compiledContext is not null)
        {
            return;
        }
        _chainTable = GC.AllocateArray<byte>(ChainTable.Entries * ChainTable.EntrySize, pinned: true);
        MemoryMarshal.Cast<byte, uint>(_chainTable.AsSpan()).Fill(ChainTable.Empty);
        _compiledContext = GC.AllocateArray<byte>(CompiledContext.Size + (CompiledContext.QueueCapacity * CompiledContext.QueueEntrySize), pinned: true);
        byte* context = CompiledContextAddress;
        // Addresses are stored in 32 bits, exact only on 32-bit hosts such as
        // WebAssembly. A compiler for a 64-bit host needs 8-byte address slots
        // in CompiledContext; these casts would silently truncate.
        *(nint*)(context + CompiledContext.Queue) = (nint)(context + CompiledContext.Size);
        *(int*)(context + CompiledContext.ChainMask) = ChainTable.Entries - 1;
        *(nint*)(context + CompiledContext.MutedTargets) = (nint)Unsafe.AsPointer(ref MemoryMarshal.GetArrayDataReference(_mutedLoopTargets));
        *(nint*)(context + CompiledContext.MutedUntil) = (nint)Unsafe.AsPointer(ref MemoryMarshal.GetArrayDataReference(_mutedLoopUntil));
        *(int*)(context + CompiledContext.MutedMask) = MutedLoopSlots - 1;
        SelectChainTable();
    }

    /// <summary>Has generated code use the chain table of the bank the window shows.</summary>
    private unsafe void SelectChainTable()
    {
        if (_compiledContext is not null)
        {
            byte[] table = _codeBank?.ChainTable ?? _chainTable!;
            *(nint*)(CompiledContextAddress + CompiledContext.ChainTable) = (nint)Unsafe.AsPointer(ref MemoryMarshal.GetArrayDataReference(table));
        }
    }

    /// <summary>
    /// Numbers a newly compiled block and enters it in the chain tables: a block in the
    /// window in that of the bank shown, where it was just compiled, any other in all.
    /// </summary>
    private void AddCompiled(DecodedBlock block)
    {
        if (_freeBlockNumbers.TryPop(out int number))
        {
            _compiledByNumber[number] = block;
        }
        else
        {
            number = _compiledByNumber.Count;
            _compiledByNumber.Add(block);
        }
        block.Number = number;
        EnsureCompiledMemory();
        // Stable registers are read for the block C# enters, so blocks reading them are entered from C# only.
        if (block.CachedRegisters!.Length != 0)
        {
            return;
        }
        if (block.Start >= _codeWindowStart)
        {
            WriteChainEntry(BankChainTable(_codeBank!), block);
            return;
        }
        WriteChainEntry(_chainTable!, block);
        foreach (CodeBank bank in _codeBanks)
        {
            if (bank.ChainTable is { } table)
            {
                WriteChainEntry(table, block);
            }
        }
    }

    /// <summary>The chain table of the bank shown, which starts with the blocks outside the window.</summary>
    private byte[] BankChainTable(CodeBank bank)
    {
        if (bank.ChainTable is null)
        {
            bank.ChainTable = GC.AllocateUninitializedArray<byte>(_chainTable!.Length, pinned: true);
            _chainTable.CopyTo(bank.ChainTable, 0);
            SelectChainTable();
        }
        return bank.ChainTable;
    }

    /// <summary>Removes a block from the chain tables and frees its number, before its function is released.</summary>
    private void RemoveCompiled(DecodedBlock block)
    {
        RemoveChainEntry(_chainTable, block);
        foreach (CodeBank bank in _codeBanks)
        {
            RemoveChainEntry(bank.ChainTable, block);
        }
        _compiledByNumber[block.Number] = null;
        _freeBlockNumbers.Push(block.Number);
        block.Number = -1;
    }

    /// <summary>Forgets every compiled block, before all are released.</summary>
    private void RemoveAllCompiled()
    {
        foreach (DecodedBlock? block in _compiledByNumber)
        {
            if (block is not null)
            {
                block.Number = -1;
            }
        }
        _compiledByNumber.Clear();
        _freeBlockNumbers.Clear();
        MemoryMarshal.Cast<byte, uint>(_chainTable.AsSpan()).Fill(ChainTable.Empty);
        foreach (CodeBank bank in _codeBanks)
        {
            MemoryMarshal.Cast<byte, uint>(bank.ChainTable.AsSpan()).Fill(ChainTable.Empty);
        }
    }

    /// <summary>The slot of a block starting at an address, in a pinned table.</summary>
    private static unsafe byte* ChainEntry(byte[] table, uint start)
    {
        return (byte*)Unsafe.AsPointer(ref MemoryMarshal.GetArrayDataReference(table))
            + ((ChainTable.Index(start) & (ChainTable.Entries - 1)) * ChainTable.EntrySize);
    }

    // Another block may have taken the slot since: numbers tell them apart.
    private static unsafe void RemoveChainEntry(byte[]? table, DecodedBlock block)
    {
        if (table is null)
        {
            return;
        }
        byte* entry = ChainEntry(table, block.Start);
        if (*(uint*)(entry + ChainTable.Start) == block.Start && *(int*)(entry + ChainTable.Block) == block.Number)
        {
            *(uint*)(entry + ChainTable.Start) = ChainTable.Empty;
        }
    }

    // What the run loop and the block executor would compute on entering the block.
    private static unsafe void WriteChainEntry(byte[] table, DecodedBlock block)
    {
        DecodedInstruction[] instructions = block.Instructions;
        ref readonly DecodedInstruction first = ref instructions[0];
        byte* entry = ChainEntry(table, block.Start);
        *(uint*)(entry + ChainTable.Start) = block.Start;
        *(int*)(entry + ChainTable.Function) = block.Compiled;
        *(int*)(entry + ChainTable.Block) = block.Number;
        *(int*)(entry + ChainTable.MaximumCycles) = block.MaximumCycles;
        *(uint*)(entry + ChainTable.FirstPreviousStalls) = first.PreviousStalls;
        *(uint*)(entry + ChainTable.FirstOlderStalls) = first.OlderStalls;
        *(uint*)(entry + ChainTable.FirstMultiplyStalls) = first.PreviousStalls & PipelineHazards.Multiply;
        *(uint*)(entry + ChainTable.FirstHazards) = first.Hazards;
        uint secondPrevious = 0;
        uint secondOlder = 0;
        if (instructions.Length > 1)
        {
            secondPrevious = instructions[1].PreviousStalls;
            secondOlder = instructions[1].OlderStalls;
        }
        *(uint*)(entry + ChainTable.SecondPreviousStalls) = secondPrevious;
        *(uint*)(entry + ChainTable.SecondOlderStalls) = secondOlder;
        *(uint*)(entry + ChainTable.SecondMultiplyStalls) = secondPrevious & PipelineHazards.Multiply;
        *(int*)(entry + ChainTable.Flags) = (block.RomInstruction != 0 ? ChainTable.FlagRom : 0)
            | (first.Flushes ? ChainTable.FlagFirstFlushes : 0);
    }
}
