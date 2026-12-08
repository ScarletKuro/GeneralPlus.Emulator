// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using GeneralPlus.Core.Cpu.Compilation;

namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Compiled execution (docs/WASM_RECOMPILER.md): with a compiled-code host,
/// blocks that run often are translated to WebAssembly and run instead of
/// the block executor, with the same semantics. Without a host nothing here
/// runs.
/// </summary>
public sealed partial class UnspCpu
{
    // Runs of a block before it is compiled: rarely run code is not worth a module.
    private const int CompileThreshold = 64;
    // Compiled runs after which a block's exits are reviewed.
    private const int ExitReviewRuns = 256;

    private CompiledCodeHost? _compiledCode;
    private unsafe byte* _compiledContext;
    private unsafe byte* _compiledQueue;

    /// <summary>Runs blocks as generated WebAssembly when set; null interprets everything.</summary>
    /// <remarks>Set it only to a host whose self-test passed. Changing it discards decoded blocks.</remarks>
    public unsafe CompiledCodeHost? CompiledCode
    {
        get => _compiledCode;
        set
        {
            _compiledCode = value;
            if (value is not null && _compiledContext == null)
            {
                // Never freed: one small block for the CPU's lifetime, at a fixed address.
                _compiledContext = (byte*)NativeMemory.AllocZeroed(CompiledContext.Size);
                _compiledQueue = (byte*)NativeMemory.AllocZeroed(CompiledContext.QueueCapacity * CompiledContext.QueueEntrySize);
            }
            InvalidateDecodedBlocks();
        }
    }

    /// <summary>Blocks compiled to WebAssembly so far.</summary>
    public int CompiledBlocks { get; private set; }

    /// <summary>Blocks that ran often enough to compile but have instructions without a translation.</summary>
    public int UncompilableBlocks { get; private set; }

    /// <summary>Compiled blocks returned to the interpreter because they left their generated code on most runs.</summary>
    public int InterpretedAgainBlocks { get; private set; }

    /// <summary>Whether <paramref name="block"/> runs compiled now, compiling it once it has run often enough.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool UseCompiled(DecodedBlock block)
    {
        if (block.Compiled < 0)
        {
            if (block.Compiled == DecodedBlock.Uncompilable || ++block.Executions < CompileThreshold)
            {
                return false;
            }
            Compile(block);
            if (block.Compiled < 0)
            {
                return false;
            }
        }
        // Compiled code reads RAM and stores to it directly.
        return _directRam is not null && DirectRamWrites;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Compile(DecodedBlock block)
    {
        if (!BlockTranslator.CanTranslate(block))
        {
            block.Compiled = DecodedBlock.Uncompilable;
            UncompilableBlocks++;
            return;
        }
        try
        {
            uint[] addresses = InstructionAddresses(block);
            byte[] module = BlockTranslator.Translate(block, addresses, _bus, out uint[] cachedRegisters);
            block.Addresses = addresses;
            block.CachedRegisters = cachedRegisters;
            block.Compiled = _compiledCode!.Install(module);
            CompiledBlocks++;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            block.Compiled = DecodedBlock.Uncompilable;
            UncompilableBlocks++;
        }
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
                    or BlockInstructionKind.ExtendedImmediate6 or BlockInstructionKind.ExtendedRegister:
                    pc = (pc + 2) & ProgramCounterMask;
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
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private unsafe uint RunCompiledBlock(DecodedBlock block, uint pc, bool observeLoops, out int lastCycles, out int executed)
    {
        ref CpuState state = ref _state;
        uint entryPrevious = state.PipelineHazards;
        uint entryOlder = state.PipelineOlderHazards;
        DecodedInstruction[] instructions = block.Instructions;
        uint[] addresses = block.Addresses!;
        _busAccess = false;
        _leaveBlock = false;
        _instructionAccess = 0;
        ref readonly DecodedInstruction first = ref instructions[0];
        int stall0 = Stalls(in first, entryPrevious, entryOlder);
        int stall1 = instructions.Length > 1
            ? Stalls(in instructions[1], first.Hazards, first.Flushes ? 0 : entryPrevious)
            : 0;
        // After the block's own taken jump, which empties the pipeline.
        int loopStall0 = Stalls(in first, 0, 0);
        int loopStall1 = instructions.Length > 1 ? Stalls(in instructions[1], first.Hazards, 0) : 0;
        byte* context = _compiledContext;
        *(int*)(context + CompiledContext.LoopStall0) = loopStall0;
        *(int*)(context + CompiledContext.LoopStall1) = loopStall1;
        int index = 0;
        int cycles = 0;
        // Instructions of iterations the compiled code completed by running the block again.
        int looped = 0;
        int exits = 0;
        fixed (CpuState* statePointer = &_state)
        fixed (ushort* ram = _directRam)
        fixed (byte* flash = _directFlash)
        {
            *(int*)(context + CompiledContext.State) = (int)(nint)statePointer;
            *(int*)(context + CompiledContext.Ram) = (int)(nint)ram;
            *(int*)(context + CompiledContext.Flash) = (int)(nint)flash;
            *(int*)(context + CompiledContext.FlashMask) = (int)_directFlashMask;
            *(int*)(context + CompiledContext.Queue) = (int)(nint)_compiledQueue;
            *(int*)(context + CompiledContext.QueueCount) = 0;
            bool fastPaths = !_bus.Observed;
            *(int*)(context + CompiledContext.FastPaths) = fastPaths ? 1 : 0;
            uint[] cached = block.CachedRegisters!;
            while (true)
            {
                *(int*)(context + CompiledContext.Start) = index;
                *(int*)(context + CompiledContext.Stall0) = looped == 0 ? stall0 : loopStall0;
                *(int*)(context + CompiledContext.Stall1) = looped == 0 ? stall1 : loopStall1;
                *(long*)(context + CompiledContext.Pending) = PendingCycles;
                SetLoopBounds(context, block, observeLoops, looped);
                if (fastPaths)
                {
                    // Stable registers hold their value for the call, which ends before the next edge.
                    for (int slot = 0; slot < cached.Length; slot++)
                    {
                        *(int*)(context + CompiledContext.Cache + slot * 4) = _bus.PeekStable(cached[slot]);
                    }
                }
                var exit = (CompiledExit)_compiledCode!.Run(block.Compiled, (nint)context);
                ApplyQueuedWrites(context);
                PendingCycles = *(long*)(context + CompiledContext.Pending);
                index = *(int*)(context + CompiledContext.ExitIndex);
                cycles = *(int*)(context + CompiledContext.LastCycles);
                looped += *(int*)(context + CompiledContext.Looped);
                if (exit == CompiledExit.Completed)
                {
                    pc = *(uint*)(context + CompiledContext.NextPc);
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
                cycles = instruction.Cycles + (index == 0 ? (looped == 0 ? stall0 : loopStall0)
                    : index == 1 ? (looped == 0 ? stall1 : loopStall1) : 0);
                pc = ExecuteBlockInstruction(in instruction, (addresses[index] + instruction.HandlerOffset) & ProgramCounterMask);
                PendingCycles += cycles;
                index++;
                if (_busAccess)
                {
                    if ((_instructionAccess & AccessBranchTaken) != 0 || _leaveBlock || StopRequested || ClockChangePending
                        || PendingCycles + block.RemainingMaximumCycles[index] >= EventCycleBudget || InterruptAcceptable())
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
            // An iteration after the block's own jump started with an empty pipeline.
            state.PipelineOlderHazards = index >= 2 ? instructions[index - 2].Hazards : looped == 0 ? entryPrevious : 0;
        }
        InstructionCount += (ulong)(index + looped);
        RomInstructionCount += (ulong)(index + looped) * block.RomInstruction;
        state.CycleBudget = -cycles;
        _deferInterruptSample = false;
        lastCycles = cycles;
        executed = index + looped;
        ReviewExits(block, exits, index + looped);
        return pc;
    }

    /// <summary>
    /// A compiled block that leaves its generated code often, for little work
    /// in it, is slower than the block executor: an exit costs two calls and
    /// the instruction run here, about the saving on six compiled instructions,
    /// and each compiled run has a fixed cost. After a number of runs such a
    /// block is interpreted again for good, so compiled execution is not
    /// slower where the translator covers too little.
    /// </summary>
    private void ReviewExits(DecodedBlock block, int exits, int executed)
    {
        if (block.CompiledRuns >= ExitReviewRuns)
        {
            return;
        }
        block.CompiledExits += exits;
        block.CompiledInstructions += executed - exits;
        if (++block.CompiledRuns == ExitReviewRuns
            && block.CompiledExits * 6L + ExitReviewRuns * 6L > block.CompiledInstructions)
        {
            block.Compiled = DecodedBlock.Uncompilable;
            InterpretedAgainBlocks++;
        }
    }

    /// <summary>
    /// Runs the effects of the writes the call queued, in order, before
    /// anything else can observe the peripherals they change.
    /// </summary>
    private unsafe void ApplyQueuedWrites(byte* context)
    {
        int count = *(int*)(context + CompiledContext.QueueCount);
        if (count == 0)
        {
            return;
        }
        ushort* entry = (ushort*)_compiledQueue;
        for (int index = 0; index < count; index++, entry += CompiledContext.QueueEntrySize / 2)
        {
            _bus.ApplyQueuedWrite(entry[0], entry[1], entry[2], entry[3]);
        }
        *(int*)(context + CompiledContext.QueueCount) = 0;
    }

    /// <summary>
    /// Whether and how far the compiled code may run the block again from its
    /// start: only where the run loop, after the block's taken jump, would
    /// neither take an interrupt, apply a clock change, stop, nor report the
    /// loop, and would start the block again within the cycle budget.
    /// </summary>
    private unsafe void SetLoopBounds(byte* context, DecodedBlock block, bool observeLoops, int looped)
    {
        bool allow = _state.PendingInterrupts == 0 && !ClockChangePending && !StopRequested;
        int limit = int.MaxValue;
        if (allow && observeLoops)
        {
            // The run loop reports a backward branch unless its target is muted
            // after the iteration: InstructionCount then is below the mute's end.
            int slot = (int)(block.Start % MutedLoopSlots);
            if (ObserveEveryInstruction || _mutedLoopTargets[slot] != block.Start)
            {
                allow = false;
            }
            else
            {
                ulong done = InstructionCount + (ulong)looped;
                ulong until = _mutedLoopUntil[slot];
                limit = done >= until ? 0 : (int)Math.Min(until - done, int.MaxValue);
            }
        }
        *(int*)(context + CompiledContext.AllowLoop) = allow ? 1 : 0;
        *(int*)(context + CompiledContext.InstructionLimit) = limit;
        *(long*)(context + CompiledContext.LoopLimit) = EventCycleBudget - block.MaximumCycles;
    }
}
