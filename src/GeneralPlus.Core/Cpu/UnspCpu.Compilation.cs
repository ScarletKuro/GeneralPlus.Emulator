// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.CompilerServices;
using GeneralPlus.Core.Cpu.Compilation;

namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Compiled execution (docs/RECOMPILER.md): with a block compiler,
/// blocks that run often are compiled to host code and run instead of the
/// block executor, with the same semantics. Without a compiler nothing here
/// runs.
/// </summary>
public sealed partial class UnspCpu
{
    // Compiled runs after which a block's exits are reviewed.
    private const int ExitReviewRuns = 256;
    // Interpreted runs a block rests after a review it failed, doubling with each further failure.
    private const int RestRuns = 4096;
    private const int MaximumRestShift = 8;

    private BlockCompiler? _compiler;
    // Compilations beside the emulation whose blocks still wait for them.
    private readonly HashSet<BlockCompilation> _compilations = [];
    // The compiler's CompileThreshold, read once: the interpreter checks it on every block run.
    private int _compileThreshold;

    /// <summary>Compiles and runs blocks when set; null interprets everything.</summary>
    /// <remarks>
    /// Set it only to a compiler that works on this host. Changing it releases
    /// the functions this CPU compiled and discards decoded blocks; clear it
    /// when the CPU is no longer used, so its functions are released.
    /// </remarks>
    public BlockCompiler? BlockCompiler
    {
        get => _compiler;
        set
        {
            InvalidateDecodedBlocks();
            _compiler = value;
            _compileThreshold = value?.CompileThreshold ?? int.MaxValue;
        }
    }

    /// <summary>Blocks compiled so far.</summary>
    public int CompiledBlocks { get; private set; }

    /// <summary>Blocks that ran often enough to compile but whose first instructions have no translation.</summary>
    public int UncompilableBlocks { get; private set; }

    /// <summary>Reviews that sent a compiled block back to the interpreter for a while, as it gained too little.</summary>
    public int InterpretedAgainBlocks { get; private set; }

    /// <summary>Whether <paramref name="block"/> runs compiled now, compiling it once it has run often enough.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool UseCompiled(DecodedBlock block)
    {
        if (block.Compiled < 0)
        {
            if (block.Compiled == DecodedBlock.Uncompilable || ++block.Executions < _compileThreshold)
            {
                return false;
            }
            Compile(block);
            if (block.Compiled < 0)
            {
                return false;
            }
        }
        if (block.Resting > 0)
        {
            // Interpreted after a failed review; reviewed again once the rest ends.
            block.Resting--;
            return false;
        }
        // Compiled code reads RAM and stores to it directly.
        return _directRam is not null && DirectRamWrites;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Compile(DecodedBlock block)
    {
        if (block.Compilation is { } compilation)
        {
            if (compilation.IsCompleted)
            {
                block.Compilation = null;
                _compilations.Remove(compilation);
                Install(block, compilation);
            }
            return;
        }
        BlockInstruction[] instructions = CompilerInstructions(block);
        if (!_compiler!.CanCompile(instructions))
        {
            RejectBlock(block);
            return;
        }
        try
        {
            uint[] addresses = InstructionAddresses(block);
            block.Addresses = addresses;
            block.Compilation = _compiler.Begin(instructions, addresses, _bus, Layout);
            if (block.Compilation is null)
            {
                int function = _compiler.Compile(instructions, addresses, _bus, Layout, out uint[] cachedRegisters);
                Install(block, function, cachedRegisters);
            }
            else
            {
                _compilations.Add(block.Compilation);
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            RejectBlock(block);
        }
    }

    /// <summary>Takes over a block compiled beside the emulation.</summary>
    private void Install(DecodedBlock block, BlockCompilation compilation)
    {
        try
        {
            int function = compilation.Install(out uint[] cachedRegisters);
            Install(block, function, cachedRegisters);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            RejectBlock(block);
        }
    }

    private void Install(DecodedBlock block, int function, uint[] cachedRegisters)
    {
        block.CachedRegisters = cachedRegisters;
        block.Compiled = function;
        AddCompiled(block);
        CompiledBlocks++;
    }

    private void RejectBlock(DecodedBlock block)
    {
        block.Compiled = DecodedBlock.Uncompilable;
        UncompilableBlocks++;
    }

    /// <summary>A block's instructions as a <see cref="BlockCompiler"/> receives them.</summary>
    private static BlockInstruction[] CompilerInstructions(DecodedBlock block)
    {
        DecodedInstruction[] decoded = block.Instructions;
        var instructions = new BlockInstruction[decoded.Length];
        for (int index = 0; index < decoded.Length; index++)
        {
            ref readonly DecodedInstruction instruction = ref decoded[index];
            instructions[index] = new BlockInstruction(instruction.Kind, instruction.Opcode, instruction.Operand, instruction.Target, instruction.Cycles,
                instruction.Hazards, instruction.Flushes);
        }
        return instructions;
    }

    /// <summary>Releases the function of a block that is being discarded.</summary>
    private void ReleaseCompiled(DecodedBlock block)
    {
        if (block.Compiled >= 0 && block.Number >= 0)
        {
            RemoveCompiled(block);
            _compiler!.Release(block.Compiled);
            block.Compiled = DecodedBlock.NotCompiled;
        }
    }

    /// <summary>Gives up the compilation of a block that is being discarded.</summary>
    private void AbandonCompilation(DecodedBlock block)
    {
        BlockCompilation compilation = block.Compilation!;
        block.Compilation = null;
        _compilations.Remove(compilation);
        compilation.Abandon();
    }

    /// <summary>Gives up every compilation still waited for, before the decoded blocks are discarded.</summary>
    private void AbandonAllCompilations()
    {
        foreach (BlockCompilation compilation in _compilations)
        {
            compilation.Abandon();
        }
        _compilations.Clear();
    }

    /// <summary>Releases the functions of every compiled block, before the decoded blocks are discarded.</summary>
    private void ReleaseAllCompiled()
    {
        foreach (DecodedBlock? block in _compiledByNumber)
        {
            if (block is not null)
            {
                _compiler!.Release(block.Compiled);
                block.Compiled = DecodedBlock.NotCompiled;
            }
        }
        RemoveAllCompiled();
    }

    /// <summary>
    /// The address of each instruction of a block, as the decoder walked it,
    /// then the address after the last one. Calls and forward gotos the block
    /// followed continue at their targets, read from the code, which is
    /// read-only while the block exists; predicted returns at their target.
    /// </summary>
    private uint[] InstructionAddresses(DecodedBlock block)
    {
        DecodedInstruction[] instructions = block.Instructions;
        var addresses = new uint[instructions.Length + 1];
        uint pc = block.Start;
        for (int index = 0; index < instructions.Length; index++)
        {
            ref readonly DecodedInstruction instruction = ref instructions[index];
            addresses[index] = pc;
            switch (instruction.Kind)
            {
                case BlockInstructionKind.Call:
                case BlockInstructionKind.Goto:
                    pc = ((uint)(instruction.Opcode & 0x3f) << 16) | ReadMemory(pc + 1);
                    break;
                case BlockInstructionKind.Return when instruction.Target != NoTarget:
                    pc = instruction.Target;
                    break;
                case BlockInstructionKind.AluImmediate16 or BlockInstructionKind.AluDirect16 or BlockInstructionKind.AluStoreDirect16
                    or BlockInstructionKind.ExtendedImmediate6 or BlockInstructionKind.ExtendedRegister
                    or BlockInstructionKind.ExtendedStack:
                    pc = (pc + 2) & ProgramCounterMask;
                    break;
                case BlockInstructionKind.ExtendedImmediate16:
                    pc = (pc + 3) & ProgramCounterMask;
                    break;
                default:
                    pc = (pc + 1) & ProgramCounterMask;
                    break;
            }
        }
        addresses[^1] = pc;
        return addresses;
    }

    /// <summary>
    /// Run a compiled block with the semantics of <see cref="ExecuteBlock"/>:
    /// the generated code runs until an instruction needs C#, which runs here
    /// with the executor's checks, and the generated code resumes after it.
    /// Generated code may chain into further compiled blocks where the run
    /// loop would only have started them; the block a call ends in is the
    /// current block, whose exits and end are handled here, and whose
    /// <see cref="DecodedBlock.RomInstruction"/> is returned.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private unsafe uint RunCompiledBlock(DecodedBlock block, uint pc, bool observeLoops, out int lastCycles, out int executed, out ulong romInstruction)
    {
        ref CpuState state = ref _state;
        uint entryPrevious = state.PipelineHazards;
        uint entryOlder = state.PipelineOlderHazards;
        DecodedBlock current = block;
        DecodedInstruction[] instructions = current.Instructions;
        uint[] addresses = current.Addresses!;
        _busAccess = false;
        _leaveBlock = false;
        _instructionAccess = 0;
        ref readonly DecodedInstruction first = ref instructions[0];
        EnsureCompiledMemory();
        byte* context = CompiledContextAddress;
        byte* queue = context + CompiledContext.Size;
        // The entry stalls; generated code keeps them, and those of blocks it chains into, up to date.
        *(int*)(context + CompiledContext.Stall0) = Stalls(in first, entryPrevious, entryOlder);
        *(int*)(context + CompiledContext.Stall1) = instructions.Length > 1
            ? Stalls(in instructions[1], first.Hazards, first.Flushes ? 0 : entryPrevious)
            : 0;
        *(uint*)(context + CompiledContext.EntryPrevious) = entryPrevious;
        // After the block's own taken jump, which empties the pipeline.
        *(int*)(context + CompiledContext.LoopStall0) = Stalls(in first, 0, 0);
        *(int*)(context + CompiledContext.LoopStall1) = instructions.Length > 1 ? Stalls(in instructions[1], first.Hazards, 0) : 0;
        *(int*)(context + CompiledContext.CurrentBlock) = current.Number;
        *(int*)(context + CompiledContext.CurrentRom) = (int)current.RomInstruction;
        *(int*)(context + CompiledContext.ChainedInstructions) = 0;
        *(int*)(context + CompiledContext.ChainedRomInstructions) = 0;
        int index = 0;
        int cycles = 0;
        // Instructions of the current block's iterations the compiled code completed by running it again.
        int looped = 0;
        // Iterations of blocks left by chaining that earlier calls completed, which the chaining code does not know.
        int leftLooped = 0;
        ulong leftLoopedRom = 0;
        int exits = 0;
        // The state lives in this object and RAM and flash belong to the bus,
        // so they are pinned for the call; the CPU's own tables are pinned for
        // good and their addresses are written once (EnsureCompiledMemory).
        fixed (CpuState* statePointer = &_state)
        fixed (ushort* ram = _directRam)
        fixed (byte* flash = _directFlash)
        {
            *(nint*)(context + CompiledContext.State) = (nint)statePointer;
            *(nint*)(context + CompiledContext.Ram) = (nint)ram;
            *(nint*)(context + CompiledContext.Flash) = (nint)flash;
            *(int*)(context + CompiledContext.FlashMask) = (int)_directFlashMask;
            *(int*)(context + CompiledContext.QueueCount) = 0;
            bool fastPaths = !_bus.Observed;
            *(int*)(context + CompiledContext.FastPaths) = fastPaths ? 1 : 0;
            while (true)
            {
                *(int*)(context + CompiledContext.Start) = index;
                *(long*)(context + CompiledContext.Pending) = PendingCycles;
                // Instructions completed before the call, but those of blocks it left by chaining, which it counts itself.
                ulong before = InstructionCount + (ulong)(leftLooped + looped);
                *(ulong*)(context + CompiledContext.InstructionBase) = before;
                SetLoopBounds(context, current, observeLoops, before + (ulong)*(int*)(context + CompiledContext.ChainedInstructions));
                // In the pinned state; per call, as an instruction run on an exit may change the interrupt level.
                *(nint*)(context + CompiledContext.ShiftBuffer) = (nint)Unsafe.AsPointer(ref ShiftContext);
                if (fastPaths)
                {
                    *(int*)(context + CompiledContext.IdleReadsZero) = _bus.IdleReadsZero ? 1 : 0;
                    // Stable registers hold their value for the call, which ends before the next edge.
                    uint[] cached = current.CachedRegisters!;
                    for (int slot = 0; slot < cached.Length; slot++)
                    {
                        *(int*)(context + CompiledContext.Cache + (slot * 4)) = _bus.PeekStable(cached[slot]);
                    }
                }
                var exit = (CompiledExit)_compiler!.Run(current.Compiled, (nint)context);
                ApplyQueuedWrites(context, queue);
                PendingCycles = *(long*)(context + CompiledContext.Pending);
                int number = *(int*)(context + CompiledContext.CurrentBlock);
                if (number != current.Number)
                {
                    // The call chained: the block it ended in is current now.
                    leftLooped += looped;
                    leftLoopedRom += (ulong)looped * current.RomInstruction;
                    current = _compiledByNumber[number]!;
                    instructions = current.Instructions;
                    addresses = current.Addresses!;
                    looped = 0;
                }
                index = *(int*)(context + CompiledContext.ExitIndex);
                cycles = *(int*)(context + CompiledContext.LastCycles);
                looped += *(int*)(context + CompiledContext.Looped);
                if (exit is CompiledExit.Completed or CompiledExit.CompletedBackward)
                {
                    pc = *(uint*)(context + CompiledContext.NextPc);
                    if (exit == CompiledExit.CompletedBackward)
                    {
                        _instructionAccess |= AccessBackwardBranch;
                    }
                    break;
                }
                if (exit != CompiledExit.Interpret)
                {
                    pc = *(uint*)(context + CompiledContext.NextPc);
                    _instructionAccess |= exit == CompiledExit.BackwardBranch
                        ? AccessBranchTaken | AccessBackwardBranch
                        : AccessBranchTaken;
                    index++;
                    break;
                }

                exits++;
                // As the executor: run the instruction, add its cycles, and after
                // a bus access continue only where the run loop would find
                // nothing to do.
                ref readonly DecodedInstruction instruction = ref instructions[index];
                cycles = instruction.Cycles + (index == 0 ? *(int*)(context + CompiledContext.Stall0)
                    : index == 1 ? *(int*)(context + CompiledContext.Stall1) : 0);
                pc = ExecuteBlockInstruction(in instruction, (addresses[index] + instruction.HandlerOffset) & ProgramCounterMask);
                PendingCycles += cycles;
                index++;
                if (_busAccess)
                {
                    if ((_instructionAccess & AccessBranchTaken) != 0 || _leaveBlock || StopRequested || ClockChangePending
                        || PendingCycles + current.RemainingMaximumCycles[index] >= EventCycleBudget || InterruptAcceptable())
                    {
                        break;
                    }
                    _busAccess = false;
                }
                if (index == instructions.Length)
                {
                    break;
                }
            }
        }

        // As the executor's end of block.
        if ((_instructionAccess & AccessBranchTaken) != 0)
        {
            cycles += 3;
            PendingCycles += 3;
            state.PipelineHazards = 0;
            state.PipelineOlderHazards = 0;
            _busAccess = true;
        }
        else if (instructions[index - 1].Flushes)
        {
            state.PipelineHazards = 0;
            state.PipelineOlderHazards = 0;
        }
        else
        {
            state.PipelineHazards = instructions[index - 1].Hazards;
            // Zero after an iteration of the block's own jump, which started with an empty pipeline.
            state.PipelineOlderHazards = index >= 2 ? instructions[index - 2].Hazards : *(uint*)(context + CompiledContext.EntryPrevious);
        }
        int chained = *(int*)(context + CompiledContext.ChainedInstructions) + leftLooped;
        InstructionCount += (ulong)(chained + index + looped);
        RomInstructionCount += (ulong)*(int*)(context + CompiledContext.ChainedRomInstructions) + leftLoopedRom
            + ((ulong)(index + looped) * current.RomInstruction);
        SettleBlockEnd(in instructions[index - 1], ref cycles);
        lastCycles = cycles;
        executed = chained + index + looped;
        romInstruction = current.RomInstruction;
        ReviewExits(block, exits, executed);
        return pc;
    }

    /// <summary>
    /// A compiled block that leaves its generated code often, for little work
    /// in it, is slower than the block executor: an exit costs two calls and
    /// the instruction run here, about the saving on six compiled instructions,
    /// and each compiled run has a fixed cost. After a number of runs such a
    /// block is interpreted for a while, longer after each failed review, and
    /// then reviewed again: loop lengths and paths change as a game moves on.
    /// </summary>
    private void ReviewExits(DecodedBlock block, int exits, int executed)
    {
        if (block.CompiledRuns >= ExitReviewRuns)
        {
            return;
        }
        block.CompiledExits += exits;
        block.CompiledInstructions += executed - exits;
        if (++block.CompiledRuns < ExitReviewRuns)
        {
            return;
        }
        if ((block.CompiledExits * 6L) + (ExitReviewRuns * 6L) > block.CompiledInstructions)
        {
            block.Resting = RestRuns << Math.Min(block.FailedReviews, MaximumRestShift);
            block.FailedReviews++;
            InterpretedAgainBlocks++;
        }
        // Counted afresh for the next review, after the rest.
        block.CompiledRuns = block.FailedReviews > 0 && block.Resting > 0 ? 0 : ExitReviewRuns;
        block.CompiledExits = 0;
        block.CompiledInstructions = 0;
    }

    /// <summary>
    /// Runs the effects of the writes the call queued, in order, before
    /// anything else can observe the peripherals they change.
    /// </summary>
    private unsafe void ApplyQueuedWrites(byte* context, byte* queue)
    {
        int count = *(int*)(context + CompiledContext.QueueCount);
        if (count == 0)
        {
            return;
        }
        _bus.ApplyQueuedWrites(new ReadOnlySpan<QueuedWrite>(queue, count));
        *(int*)(context + CompiledContext.QueueCount) = 0;
    }

    /// <summary>
    /// Whether and how far the compiled code may run the block again from its
    /// start, or chain into the next block: only where the run loop, after the
    /// block, would neither take an interrupt, apply a clock change, stop, nor
    /// report a loop, and would start the next block within the cycle budget.
    /// <paramref name="done"/> counts the instructions completed before the
    /// call, chained ones included, as InstructionCount will.
    /// </summary>
    private unsafe void SetLoopBounds(byte* context, DecodedBlock block, bool observeLoops, ulong done)
    {
        bool quiet = _state.PendingInterrupts == 0 && !ClockChangePending && !StopRequested;
        *(int*)(context + CompiledContext.AllowChain) = quiet && BlocksAllowed && _memoryObservation is null ? 1 : 0;
        *(int*)(context + CompiledContext.ObserveLoops) = observeLoops ? 1 : 0;
        *(long*)(context + CompiledContext.EventBudget) = EventCycleBudget;
        bool allow = quiet;
        int limit = int.MaxValue;
        if (allow && observeLoops)
        {
            // The run loop reports a backward branch unless its target is muted
            // after the iteration: InstructionCount then is below the mute's end.
            int slot = (int)(block.Start % MutedLoopSlots);
            if (ObserveEveryInstruction || _mutedLoopTargets[slot] != block.Start)
            {
                // Per block, as for blocks the call chains into: AllowLoop is for the whole call.
                limit = 0;
            }
            else
            {
                ulong until = _mutedLoopUntil[slot];
                limit = done >= until ? 0 : (int)Math.Min(until - done, int.MaxValue);
            }
        }
        *(int*)(context + CompiledContext.AllowLoop) = allow ? 1 : 0;
        *(int*)(context + CompiledContext.InstructionLimit) = limit;
        *(long*)(context + CompiledContext.LoopLimit) = EventCycleBudget - block.MaximumCycles;
    }
}
