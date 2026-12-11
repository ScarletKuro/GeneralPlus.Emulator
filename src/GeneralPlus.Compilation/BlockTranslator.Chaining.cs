// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu.Compilation;

namespace GeneralPlus.Compilation;

/// <summary>
/// Chaining: where the block ends at a known next address, and the run loop
/// would do nothing before starting the next block (C# says so per call in
/// <see cref="CompiledContext.AllowChain"/>), the function sets the context
/// up for the next compiled block as the CPU would on entering it and
/// returns that block's function negated; the compiler then calls it.
/// </summary>
public sealed partial class BlockTranslator
{
    /// <summary>
    /// Records the hazards the block leaves where it completes
    /// <paramref name="completed"/> instructions without a taken branch, as the
    /// CPU's end of block does: the next block's entry stalls depend on them.
    /// </summary>
    private void SetChainHazards(CompiledExit exit, int completed)
    {
        if (exit is not (CompiledExit.Completed or CompiledExit.CompletedBackward))
        {
            return;
        }
        ref readonly BlockInstruction last = ref _instructions[completed - 1];
        if (last.Flushes)
        {
            _code.I32Const(0).LocalSet(_chainPrevious);
            _code.I32Const(0).LocalSet(_chainOlder);
            return;
        }
        _code.I32Const((int)last.Hazards).LocalSet(_chainPrevious);
        if (completed >= 2)
        {
            _code.I32Const((int)_instructions[completed - 2].Hazards);
        }
        else
        {
            // The instruction before the block, or none after its own jump.
            _code.LocalGet(_entryPrevious);
        }
        _code.LocalSet(_chainOlder);
    }

    /// <summary>The current block's entry state, which C# reads for an exit at its first instructions.</summary>
    private void StoreEntryState()
    {
        Store(CompiledContext.Stall0, _stall0);
        Store(CompiledContext.Stall1, _stall1);
        Store(CompiledContext.EntryPrevious, _entryPrevious);
    }

    /// <summary>
    /// After the exit block: continue into the next block when it is compiled
    /// and the run loop would start it at once. Taken branches cost three
    /// more cycles and empty the pipeline, as at the end of a block.
    /// </summary>
    private void EmitChain()
    {
        _code.Block();
        // Not after an exit to C#, nor when the run loop has something to do.
        _code.LocalGet(_exit).I32Const((int)CompiledExit.Interpret).Op(StackOp.I32Eq).BrIf(0);
        Load(CompiledContext.AllowChain);
        _code.Op(StackOp.I32Eqz).BrIf(0);
        // _taken = a forward or backward branch was taken
        _code.LocalGet(_exit).I32Const((int)CompiledExit.ForwardBranch).Op(StackOp.I32Sub).I32Const(2).Op(StackOp.I32LtU).LocalSet(_taken);
        // _entry = the next address's slot, which must hold its block
        LoadAddress(CompiledContext.ChainTable);
        _code.LocalGet(_nextPc).LocalGet(_nextPc).I32Const(11).Op(StackOp.I32ShrU).Op(StackOp.I32Xor);
        Load(CompiledContext.ChainMask);
        _code.Op(StackOp.I32And).I32Const(ChainTable.EntrySize).Op(StackOp.I32Mul).Op(StackOp.I32Add).LocalSet(_entry);
        _code.LocalGet(_entry).I32Load(ChainTable.Start).LocalGet(_nextPc).Op(StackOp.I32Ne).BrIf(0);
        // As the run loop: pending + the block's maximum below the event budget.
        PendingAfterBranch();
        _code.LocalGet(_entry).I32Load(ChainTable.MaximumCycles).Op(StackOp.I64ExtendI32S).Op(StackOp.I64Add)
            .LocalGet(_context).I64Load(CompiledContext.EventBudget).Op(StackOp.I64GeS).BrIf(0);
        // While the run loop observes loops, it reports a backward branch (or
        // goto) to a target not muted after the branch, and a block runs
        // itself again only while its start stays muted.
        _code.I32Const(int.MaxValue).LocalSet(_limit);
        Load(CompiledContext.ObserveLoops);
        _code.If();
        // _done = the instruction count after this block
        _code.LocalGet(_context).I64Load(CompiledContext.InstructionBase);
        Load(CompiledContext.ChainedInstructions);
        _code.LocalGet(_exitIndex).Op(StackOp.I32Add).LocalGet(_taken).Op(StackOp.I32Add).LocalGet(_looped).Op(StackOp.I32Add)
            .Op(StackOp.I64ExtendI32U).Op(StackOp.I64Add).LocalSet(_done);
        EmitMutedLimit();
        _code.LocalGet(_exit).I32Const((int)CompiledExit.BackwardBranch).Op(StackOp.I32GeU).LocalGet(_limit).Op(StackOp.I32Eqz)
            .Op(StackOp.I32And).BrIf(1);
        _code.Op(StackOp.End);

        // Leave this block: count its instructions and the branch's cycles.
        PendingAfterBranch();
        _code.LocalSet(_pending);
        _code.LocalGet(_exitIndex).LocalGet(_taken).Op(StackOp.I32Add).LocalGet(_looped).Op(StackOp.I32Add).LocalSet(_temporary);
        _code.LocalGet(_context);
        Load(CompiledContext.ChainedInstructions);
        _code.LocalGet(_temporary).Op(StackOp.I32Add).I32Store(CompiledContext.ChainedInstructions);
        _code.LocalGet(_context);
        Load(CompiledContext.ChainedRomInstructions);
        _code.LocalGet(_temporary);
        Load(CompiledContext.CurrentRom);
        _code.Op(StackOp.I32Mul).Op(StackOp.I32Add).I32Store(CompiledContext.ChainedRomInstructions);
        // No hazards remain after a taken branch.
        _code.I32Const(0).LocalGet(_chainPrevious).LocalGet(_taken).Select(CodeType.I32).LocalSet(_chainPrevious);
        _code.I32Const(0).LocalGet(_chainOlder).LocalGet(_taken).Select(CodeType.I32).LocalSet(_chainOlder);

        // Enter the next block as the CPU would.
        _code.LocalGet(_context).I32Const(0).I32Store(CompiledContext.Start);
        _code.LocalGet(_context);
        EmitStall(ChainTable.FirstPreviousStalls, ChainTable.FirstOlderStalls, ChainTable.FirstMultiplyStalls,
            () => _code.LocalGet(_chainPrevious), () => _code.LocalGet(_chainOlder));
        _code.I32Store(CompiledContext.Stall0);
        // The second instruction follows the first; it sees no older hazards when the first flushes.
        _code.LocalGet(_context);
        EmitStall(ChainTable.SecondPreviousStalls, ChainTable.SecondOlderStalls, ChainTable.SecondMultiplyStalls,
            () => _code.LocalGet(_entry).I32Load(ChainTable.FirstHazards),
            () =>
            {
                _code.I32Const(0).LocalGet(_chainPrevious).LocalGet(_entry).I32Load(ChainTable.Flags)
                    .I32Const(ChainTable.FlagFirstFlushes).Op(StackOp.I32And).Select(CodeType.I32);
            });
        _code.I32Store(CompiledContext.Stall1);
        // After the next block's own taken jump, which empties the pipeline.
        _code.LocalGet(_context).I32Const(0).I32Store(CompiledContext.LoopStall0);
        _code.LocalGet(_context);
        EmitStall(ChainTable.SecondPreviousStalls, ChainTable.SecondOlderStalls, ChainTable.SecondMultiplyStalls,
            () => _code.LocalGet(_entry).I32Load(ChainTable.FirstHazards), () => _code.I32Const(0));
        _code.I32Store(CompiledContext.LoopStall1);
        Store(CompiledContext.EntryPrevious, _chainPrevious);
        _code.LocalGet(_context).LocalGet(_entry).I32Load(ChainTable.Block).I32Store(CompiledContext.CurrentBlock);
        _code.LocalGet(_context).LocalGet(_entry).I32Load(ChainTable.Flags).I32Const(ChainTable.FlagRom).Op(StackOp.I32And)
            .I32Store(CompiledContext.CurrentRom);
        // Its own loop bounds.
        _code.LocalGet(_context).LocalGet(_context).I64Load(CompiledContext.EventBudget)
            .LocalGet(_entry).I32Load(ChainTable.MaximumCycles).Op(StackOp.I64ExtendI32S).Op(StackOp.I64Sub)
            .I64Store(CompiledContext.LoopLimit);
        Store(CompiledContext.InstructionLimit, _limit);
        _code.I32Const(0).LocalGet(_entry).I32Load(ChainTable.Function).Op(StackOp.I32Sub).LocalSet(_exit);
        _code.Op(StackOp.End);
    }

    /// <summary>
    /// _limit = the instructions the run may complete, from _done, before the
    /// next address's mute ends, as the CPU's loop bounds: 0 when it is not
    /// muted or the mute has ended.
    /// </summary>
    private void EmitMutedLimit()
    {
        // _temporary = the slot
        _code.LocalGet(_nextPc);
        Load(CompiledContext.MutedMask);
        _code.Op(StackOp.I32And).LocalSet(_temporary);
        _code.I32Const(0).LocalSet(_limit);
        LoadAddress(CompiledContext.MutedTargets);
        _code.LocalGet(_temporary).I32Const(2).Op(StackOp.I32Shl).Op(StackOp.I32Add).I32Load().LocalGet(_nextPc).Op(StackOp.I32Eq);
        _code.If();
        // _done = until - done, when positive
        LoadAddress(CompiledContext.MutedUntil);
        _code.LocalGet(_temporary).I32Const(3).Op(StackOp.I32Shl).Op(StackOp.I32Add).I64Load().LocalGet(_done).Op(StackOp.I64Sub).LocalSet(_done);
        _code.I64Const(0).LocalGet(_done).Op(StackOp.I64LtS);
        _code.If();
        // At most int.MaxValue, as the CPU clamps it.
        _code.LocalGet(_done).I64Const(int.MaxValue).LocalGet(_done).I64Const(int.MaxValue).Op(StackOp.I64LtS).Select(CodeType.I64)
            .Op(StackOp.I32WrapI64).LocalSet(_limit);
        _code.Op(StackOp.End);
        _code.Op(StackOp.End);
    }

    // _pending plus three cycles after a taken branch, as an i64 on the stack.
    private void PendingAfterBranch()
    {
        _code.LocalGet(_pending).LocalGet(_taken).I32Const(3).Op(StackOp.I32Mul).Op(StackOp.I64ExtendI32U).Op(StackOp.I64Add);
    }

    /// <summary>
    /// An instruction's entry stall as the CPU's timing model computes it:
    /// one cycle when the previous or older hazards meet its masks, another
    /// when the previous instruction's multiplier result is among them.
    /// </summary>
    private void EmitStall(uint previousStalls, uint olderStalls, uint multiplyStalls, Action previous, Action older)
    {
        previous();
        _code.LocalGet(_entry).I32Load(previousStalls).Op(StackOp.I32And);
        older();
        _code.LocalGet(_entry).I32Load(olderStalls).Op(StackOp.I32And);
        _code.Op(StackOp.I32Or).I32Const(0).Op(StackOp.I32Ne);
        previous();
        _code.LocalGet(_entry).I32Load(multiplyStalls).Op(StackOp.I32And).I32Const(0).Op(StackOp.I32Ne);
        _code.Op(StackOp.I32Add);
    }
}
