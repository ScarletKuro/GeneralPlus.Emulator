// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.CompilerServices;

namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Block execution: straight runs of simple instructions from read-only code,
/// or from memory whose changes are tracked (UnspCpu.WritableCode.cs),
/// are decoded once and then executed without the per-instruction checks of
/// the run loop. The instruction-by-instruction path stays the reference and
/// handles everything a block cannot.
/// </summary>
/// <remarks>
/// <para>
/// A block holds specialized ALU forms, shifted and rotated register
/// operations, signed multiplies, pushes and pops of general registers,
/// conditional jumps, calls, gotos and returns, and ends at an unconditional
/// relative jump, a goto back (both close loops the run loop reports) or at
/// the first other instruction. Their memory accesses are
/// fixed by the opcode and none changes the register bank or the interrupt
/// state. The block follows the fall-through path of its jumps and is left
/// where one is taken. It follows calls and forward gotos to their targets in the same
/// memory region and predicts that a return goes back to a call it followed,
/// leaving the block when it does not. Dependency stalls between instructions
/// of the block are therefore resolved when it is decoded; calls, gotos and
/// returns empty the pipeline. The first two instructions depend on the
/// instructions before the block and are timed when it runs.
/// </para>
/// <para>
/// Each instruction still adds its cycles and counts as it completes, so a
/// hardware register access in the middle of a block sees the same machine
/// time as instruction-by-instruction execution. What a block skips are the
/// checks after each instruction: a clock change, the cycle budget, interrupt
/// sampling and loop observation. Interrupt lines and clocks change only on
/// hardware register accesses or at peripheral edges, and edges are reached
/// only through the cycle budget. A block therefore starts only when its
/// worst-case cycles stay inside the budget and no interrupt is acceptable,
/// and it stops after any instruction that accessed the bus beyond RAM and
/// ROM. The checks then run as after any instruction.
/// </para>
/// </remarks>
public sealed partial class UnspCpu
{
    // Two-way set-associative by address: the most recently used block of a
    // set in _blockCache, the other in _olderBlocks. Games run several
    // thousand distinct blocks; with 4096 slots, one game decoded about
    // 220,000 blocks per busy second again after collisions. Games also run
    // the same offsets of two 64K-word pages in turn: direct-mapped, one game
    // decoded about 28 blocks a frame again (80 KB of garbage a frame).
    private const int BlockCacheSets = 65536;
    private const int MaximumBlockLength = 32;
    private const int AlwaysCondition = 14;
    // A return target no block predicted.
    internal const uint NoTarget = uint.MaxValue;

    private DecodedBlock?[] _blockCache = new DecodedBlock?[BlockCacheSets];
    private DecodedBlock?[] _olderBlocks = new DecodedBlock?[BlockCacheSets];

    // The 4 KB flash sectors decoded blocks hold code from. Games save to
    // flash while running, one byte per program command; only writes to
    // these sectors can change decoded code.
    private const int FlashSectorShift = 12;
    private bool[] _decodedFlashSectors = [];

    // Scratch space for decoding: the instructions so far, and the return
    // addresses of the calls followed, innermost last. Games keep decoding
    // a few blocks a frame again after cache conflicts.
    private readonly List<DecodedInstruction> _decoding = new(MaximumBlockLength);
    private readonly Stack<uint> _decodingReturns = new();

    // Set by the memory paths that go through the bus and by taken jumps in
    // blocks; a block checks whether to stop after the instruction that did so.
    private bool _busAccess;

    // Set when a return goes elsewhere than the block predicted.
    private bool _leaveBlock;

    /// <summary>Forget decoded blocks: the code they were decoded from may have changed.</summary>
    /// <remarks>
    /// A flash erase or program arrives as a bus write inside a running block,
    /// whose remaining instructions were decoded before the change: that block
    /// leaves after the write, as after an unpredicted return. Outside a block
    /// the flags have no effect; each block clears them when it starts.
    /// </remarks>
    internal void InvalidateDecodedBlocks()
    {
        ReleaseAllCompiled();
        AbandonAllCompilations();
        EmptyBlockTables();
        Array.Clear(_decodedFlashSectors);
        if (_decodedCodeWords is not null)
        {
            EmptyCodeWords(_decodedCodeWords);
            _directWriteStart = 0;
        }
        _busAccess = true;
        _leaveBlock = true;
    }

    /// <summary>Flash bytes changed: forget decoded blocks if any holds code from their sectors.</summary>
    /// <param name="offset">Byte offset of the first changed byte in the flash image.</param>
    /// <param name="length">Number of bytes changed.</param>
    internal void OnFlashChanged(int offset, int length)
    {
        int last = Math.Min((offset + length - 1) >> FlashSectorShift, _decodedFlashSectors.Length - 1);
        for (int sector = offset >> FlashSectorShift; sector <= last; sector++)
        {
            if (_decodedFlashSectors[sector])
            {
                InvalidateDecodedBlocks();
                return;
            }
        }
    }

    /// <summary>Marks an instruction word decoded into a block, or the flash sector holding it.</summary>
    private void MarkDecodedWord(uint address)
    {
        if (_decodedCodeWords is not null)
        {
            uint word = CodeWord(address);
            // A bank without memory always reads the same.
            if (word >> CodeWordShift < (uint)_decodedCodeWords.Length)
            {
                ref ulong group = ref _decodedCodeWords[word >> CodeWordShift];
                if (group == 0)
                {
                    NoteFilledCodeWords((int)(word >> CodeWordShift));
                }
                group |= 1UL << (int)word;
            }
            if (word < _ramCodeEnd)
            {
                _directWriteStart = Math.Max(_directWriteStart, word + 1);
            }
            return;
        }
        _decodedFlashSectors[(int)((((address - _flashStart) * 2) & _directFlashMask) >> FlashSectorShift)] = true;
    }

    /// <summary>Whether a pending interrupt would be accepted after the next instruction.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool InterruptAcceptable()
    {
        uint pending = State.PendingInterrupts;
        return pending != 0 && (pending & AcceptableInterruptLines()) != 0;
    }

    /// <summary>Whether blocks may run now: no wait-state model, held code or loop recording.</summary>
    private bool BlocksAllowed
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => !_specialFetches && !ObserveEveryInstruction && DirectRamWrites;
    }

    /// <summary>The block starting at an address, decoding it on first use; null where none can start.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private DecodedBlock? FindBlock(uint pc)
    {
        int set = (int)(pc % BlockCacheSets);
        DecodedBlock? block = _blockCache[set];
        if (block is null || block.Start != pc)
        {
            block = FindOtherBlock(pc, set);
        }
        return block.Instructions.Length == 0 ? null : block;
    }

    /// <summary>
    /// A block not in the first way of its set: from the second way, or
    /// decoded. Either becomes the first way, the other way being the least
    /// recently used.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private DecodedBlock FindOtherBlock(uint pc, int set)
    {
        DecodedBlock? recent = _blockCache[set];
        DecodedBlock? block = _olderBlocks[set];
        if (block is null || block.Start != pc)
        {
            // The older block of the set is discarded.
            if (block is { Compiled: >= 0 })
            {
                ReleaseCompiled(block);
            }
            else if (block is { Compilation: not null })
            {
                AbandonCompilation(block);
            }
            block = DecodeBlock(pc);
            NoteFilledSet(set);
        }
        _olderBlocks[set] = recent;
        _blockCache[set] = block;
        return block;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private DecodedBlock DecodeBlock(uint start)
    {
        uint regionStart;
        uint regionEnd;
        // An empty boot region (independent boot) traps instead.
        if (start - _bootRomStart < _bootRomSize && _directRam is not null && !TrapEmptyBootRegion)
        {
            regionStart = _bootRomStart;
            regionEnd = _bootRomStart + _bootRomSize;
        }
        else if (start - _flashStart < _flashSize && (_directFlash is not null || _decodedCodeWords is not null))
        {
            regionStart = _flashStart;
            regionEnd = _flashStart + _flashSize;
        }
        else if (start >= _codeWindowStart)
        {
            regionStart = _codeWindowStart;
            regionEnd = ProgramCounterMask + 1;
        }
        else if (start < _ramCodeEnd && _decodedCodeWords is not null && _compiler is null)
        {
            // Compiled code stores to RAM directly, so with it nothing would notice changed code.
            regionStart = 0;
            regionEnd = _ramCodeEnd;
        }
        else
        {
            // Other code running from internal RAM, which may change: cached as empty, so
            // finding that out again stays cheap.
            return DecodedBlock.Empty(start);
        }

        List<DecodedInstruction> instructions = _decoding;
        Stack<uint> returns = _decodingReturns;
        instructions.Clear();
        returns.Clear();
        uint pc = start;
        // Every word inspected decides the cached result, an empty block or
        // where a block ends included, so a change to its sector discards it.
        bool changeable = regionStart == _flashStart || _decodedCodeWords is not null;
        while (instructions.Count < MaximumBlockLength && pc - regionStart < regionEnd - regionStart)
        {
            ushort op = ReadMemory(pc);
            if (changeable)
            {
                MarkDecodedWord(pc);
            }
            DecodedInstruction instruction;
            int words;
            if (op == 0xff80)
            {
                if (changeable && pc + 1 < regionEnd)
                {
                    MarkDecodedWord(pc + 1);
                }
                if (pc + 1 >= regionEnd || !TryDecodeExtendedBlockInstruction(ReadMemory(pc + 1), out instruction))
                {
                    break;
                }
                words = instruction.Kind == BlockInstructionKind.ExtendedImmediate16 ? 3 : 2;
            }
            else if (!TryDecodeBlockInstruction(op, out instruction, out words)
                || (_compiler is not null && instruction.Kind is BlockInstructionKind.BitOperation or BlockInstructionKind.BitOperationDirect16))
            {
                // Compilers do not translate bit operations, and one would keep its whole block from being compiled.
                break;
            }
            if (pc + (uint)words > regionEnd)
            {
                break;
            }
            if (changeable)
            {
                for (uint word = 1; word < (uint)words; word++)
                {
                    MarkDecodedWord(pc + word);
                }
            }
            if (instruction.Kind is BlockInstructionKind.AluImmediate16 or BlockInstructionKind.AluDirect16
                or BlockInstructionKind.AluStoreDirect16 or BlockInstructionKind.BitOperationDirect16)
            {
                // The code does not change while the block exists.
                instruction.Operand = ReadMemory(pc + 1);
            }
            else if (instruction.Kind == BlockInstructionKind.ExtendedImmediate16)
            {
                instruction.Operand = ReadMemory(pc + 2);
            }
            uint next = pc + (uint)words;
            bool end = ClassifyInstruction(op) == InstructionForm.Jump && (op >> 12) == AlwaysCondition;
            if (instruction.Kind is BlockInstructionKind.Call or BlockInstructionKind.Goto)
            {
                // The target is in the instruction: follow it within the region.
                uint target = ((uint)(op & 0x3f) << 16) | ReadMemory(pc + 1);
                // A goto back closes a loop: end the block so the run loop
                // reports it, as it does a backward relative jump.
                bool backwardGoto = instruction.Kind == BlockInstructionKind.Goto && target <= pc;
                if (!backwardGoto && target - regionStart < regionEnd - regionStart)
                {
                    if (instruction.Kind == BlockInstructionKind.Call)
                    {
                        returns.Push(next);
                    }
                    next = target;
                }
                else
                {
                    end = true;
                }
            }
            else if (instruction.Kind == BlockInstructionKind.InterruptReturn)
            {
                // The return address and the interrupt state come from the stack.
                end = true;
            }
            else if (instruction.Kind == BlockInstructionKind.Return)
            {
                // Predict a return to the followed call; the executor leaves
                // the block when the popped address differs.
                if (returns.TryPop(out uint returnAddress))
                {
                    instruction.Target = returnAddress;
                    next = returnAddress;
                }
                else
                {
                    end = true;
                }
            }
            instructions.Add(instruction);
            pc = next;
            // Conditional jumps continue the block on their fall-through path.
            if (end)
            {
                break;
            }
        }
        if (instructions.Count == 0)
        {
            return DecodedBlock.Empty(start);
        }

        DecodedInstruction[] decoded = instructions.ToArray();
        // Stalls on instructions of the block itself are known now.
        for (int index = 2; index < decoded.Length; index++)
        {
            ref DecodedInstruction instruction = ref decoded[index];
            // A flush empties the pipeline: nothing before it can stall the next two.
            uint older = decoded[index - 1].Flushes ? 0 : decoded[index - 2].Hazards;
            instruction.Cycles += Stalls(in instruction, decoded[index - 1].Hazards, older);
        }
        var remaining = new int[decoded.Length + 1];
        // A taken branch costs three more cycles. One taken earlier skips the
        // instructions after it, which take at least as many.
        remaining[decoded.Length] = 3;
        for (int index = decoded.Length - 1; index >= 0; index--)
        {
            // Entry-dependent stalls are at most two cycles each; a nested reti takes one more.
            remaining[index] = remaining[index + 1] + decoded[index].Cycles + (index < 2 ? 2 : 0)
                + (decoded[index].Kind == BlockInstructionKind.InterruptReturn ? 1 : 0);
        }
        return new DecodedBlock(start, decoded, remaining, start >= _flashStart ? 1UL : 0UL);
    }

    /// <summary>
    /// Decode one instruction a block may hold: a specialized ALU form, a
    /// shifted or rotated register operation, a signed multiply, a jump or a
    /// push or pop of general registers, with fixed cycles and no pipeline
    /// flush; or a call, return or reti, which ends the block.
    /// </summary>
    private static bool TryDecodeBlockInstruction(ushort op, out DecodedInstruction instruction, out int words)
    {
        instruction = default;
        words = 1;
        InstructionForm form = ClassifyInstruction(op);
        bool stack = IsGeneralRegisterStackOperation(op, form);
        bool shifted = form == InstructionForm.Other && IsGeneralRegisterShift(op);
        bool multiply = form == InstructionForm.ControlGroup && IsGeneralRegisterSignedMultiply(op);
        bool unsignedMultiply = IsGeneralRegisterUnsignedMultiply(op);
        bool call = IsCall(op);
        bool @goto = IsGoto(op);
        bool @return = IsReturn(op, form);
        bool interruptReturn = op == 0x9a98;
        bool simple = form is InstructionForm.Jump or InstructionForm.AluBpOffset or InstructionForm.AluImmediate6
            or InstructionForm.AluRegister or InstructionForm.AluImmediate16 or InstructionForm.AluDirect16
            or InstructionForm.AluStoreDirect16 or InstructionForm.AluIndirect or InstructionForm.AluDirect6
            // Control group 0: DS moves, FR reads and MUL change registers
            // only. FR writes change the register bank and interrupt state.
            || (form == InstructionForm.ControlGroup && ((op >> 6) & 7) == 0 && (op & 0xf1f8) != 0xf038);
        bool bitOperation = IsBitOperation(op);
        bool directBitOperation = IsDirectBitOperation(op);
        bool terminator = call || @goto || @return || interruptReturn;
        InstructionTiming timing = BaseTimings[op];
        if (!(simple || stack || shifted || multiply || unsignedMultiply || bitOperation || directBitOperation || terminator) || op == 0xff80
            || (simple && UsesProgramCounterRegisters(op))
            || timing.Cycles == 0
            || (!terminator && (timing.Has(TimingTraits.Flush) || timing.Has(TimingTraits.TargetFetch))))
        {
            return false;
        }
        if (form is InstructionForm.AluImmediate16 or InstructionForm.AluDirect16 or InstructionForm.AluStoreDirect16
            || directBitOperation || call || @goto)
        {
            words = 2;
        }

        uint access = BlockInstructionAccess(op, form);
        instruction.Kind = call ? BlockInstructionKind.Call
            : @goto ? BlockInstructionKind.Goto
            : @return ? BlockInstructionKind.Return
            : interruptReturn ? BlockInstructionKind.InterruptReturn
            : shifted ? BlockInstructionKind.Shifted
            : multiply ? BlockInstructionKind.SignedMultiply
            : unsignedMultiply ? BlockInstructionKind.UnsignedMultiply
            : bitOperation ? BlockInstructionKind.BitOperation
            : directBitOperation ? BlockInstructionKind.BitOperationDirect16
            : form switch
        {
            InstructionForm.AluBpOffset => BlockInstructionKind.AluBpOffset,
            InstructionForm.AluImmediate6 => BlockInstructionKind.AluImmediate6,
            InstructionForm.AluRegister => BlockInstructionKind.AluRegister,
            InstructionForm.AluImmediate16 => BlockInstructionKind.AluImmediate16,
            InstructionForm.AluDirect16 => BlockInstructionKind.AluDirect16,
            InstructionForm.AluStoreDirect16 => BlockInstructionKind.AluStoreDirect16,
            InstructionForm.AluIndirect => BlockInstructionKind.AluIndirect,
            InstructionForm.AluDirect6 => BlockInstructionKind.AluDirect6,
            InstructionForm.Jump => BlockInstructionKind.Jump,
            InstructionForm.Push => BlockInstructionKind.Push,
            InstructionForm.PopOrReturn => BlockInstructionKind.Pop,
            _ => BlockInstructionKind.ControlGroup0
        };
        instruction.Opcode = op;
        instruction.HandlerOffset = 1;
        instruction.Cycles = timing.Cycles;
        // As FinishInstructionTiming: a data read waits for a data write or
        // a branch just before it.
        instruction.PreviousStalls = timing.PreviousStalls
            | ((access & AccessDataRead) * (PipelineHazards.DataWrite | PipelineHazards.Branch));
        instruction.OlderStalls = timing.OlderStalls;
        instruction.Flushes = timing.Has(TimingTraits.Flush);
        // A flush empties the pipeline, so a flushing instruction leaves no hazards.
        instruction.Hazards = instruction.Flushes ? 0 : timing.Hazards | (access & AccessDataWrite);
        instruction.Target = NoTarget;
        return true;
    }

    /// <summary>
    /// An ALU operation on a shifted or rotated register (r op rb asr/lsl/
    /// lsr/rol/ror n): it reads and writes registers and the shift context
    /// only. SR and PC are excluded, as the block keeps the program counter
    /// out of the register file, and so is the store code, which writes memory.
    /// </summary>
    private static bool IsGeneralRegisterShift(ushort op)
    {
        int operation = op >> 12;
        int mode = (op >> 6) & 7;
        int form = (op >> 3) & 7;
        bool shiftedOperand = (mode == 4 && form >= 4) || mode is 5 or 6;
        return shiftedOperand && operation <= 0xc && ((op >> 9) & 7) < SrIndex && (op & 7) < SrIndex;
    }

    /// <summary>mul rd, rs (signed): R4:R3 from two general registers.</summary>
    private static bool IsGeneralRegisterSignedMultiply(ushort op)
    {
        return (op & 0xf1f8) == 0xf108 && ((op >> 9) & 7) < SrIndex && (op & 7) < SrIndex;
    }

    /// <summary>mul.uu rd, rs: R4:R3 from two general registers.</summary>
    private static bool IsGeneralRegisterUnsignedMultiply(ushort op)
    {
        return (op & 0xf1f8) == 0xe008 && ((op >> 9) & 7) < SrIndex && (op & 7) < SrIndex;
    }

    /// <summary>A bit operation on a general register, or on the word one points to.</summary>
    private static bool IsBitOperation(ushort op)
    {
        // The bit's number is in the opcode or in a register.
        bool numbered = (op & 0xf1c0) is 0xe040 or 0xe180 or 0xe1c0;
        bool byRegister = (op & 0xf1c8) is 0xe000 or 0xe100 or 0xe140 && (op & 7) < SrIndex;
        return (numbered || byRegister) && ((op >> 9) & 7) < SrIndex;
    }

    /// <summary>A bit operation on [A16] or [DS:A16].</summary>
    private static bool IsDirectBitOperation(ushort op) => (op & 0xf3c0) == 0xf240;

    /// <summary>call A22: pushes PC and SR, then jumps.</summary>
    private static bool IsCall(ushort op)
    {
        return (op & 0xf3c0) == 0xf040;
    }

    /// <summary>goto A22 (JMPF): jumps to the code-segment bits and the next word.</summary>
    private static bool IsGoto(ushort op)
    {
        return (op & 0xffc0) == 0xfe80;
    }

    /// <summary>
    /// A pop whose register list ends with PC through a stack pointer in
    /// R0-R5, such as retf or pop bp, sr, pc. Reti also changes the interrupt
    /// state and register bank.
    /// </summary>
    private static bool IsReturn(ushort op, InstructionForm form)
    {
        int count = (op >> 3) & 7;
        int register = (op >> 9) & 7;
        int stackPointer = op & 7;
        return form == InstructionForm.PopOrReturn && op != 0x9a98 && count != 0
            && register + count == PcIndex && stackPointer < SrIndex;
    }

    /// <summary>
    /// Decode an extended instruction (0xff80 and its extension word) a block
    /// may hold: the specialized register and IM6 forms, which access no
    /// memory, and push or pop of R8-R15. As the Extended handler does,
    /// timing comes from the extension.
    /// </summary>
    private static bool TryDecodeExtendedBlockInstruction(ushort extension, out DecodedInstruction instruction)
    {
        instruction = default;
        InstructionTiming timing = ExtendedTimings[extension];
        if (IsExtendedImmediate16(extension))
        {
            if (timing.Cycles == 0 || timing.Has(TimingTraits.Flush) || timing.Has(TimingTraits.TargetFetch))
            {
                return false;
            }
            instruction.Kind = BlockInstructionKind.ExtendedImmediate16;
            instruction.Opcode = extension;
            instruction.HandlerOffset = 3;
            instruction.Cycles = timing.Cycles;
            instruction.PreviousStalls = timing.PreviousStalls;
            instruction.OlderStalls = timing.OlderStalls;
            instruction.Hazards = timing.Hazards;
            instruction.Target = NoTarget;
            return true;
        }
        if (IsExtendedStackOperation(extension))
        {
            if (timing.Cycles == 0 || timing.Has(TimingTraits.Flush) || timing.Has(TimingTraits.TargetFetch))
            {
                return false;
            }
            // As FinishInstructionTiming: a pop reads data, so it waits for a
            // data write or a branch just before it; a push writes data.
            uint access = (extension & 0x8000) != 0 ? AccessDataWrite : AccessDataRead;
            instruction.Kind = BlockInstructionKind.ExtendedStack;
            instruction.Opcode = extension;
            instruction.HandlerOffset = 2;
            instruction.Cycles = timing.Cycles;
            instruction.PreviousStalls = timing.PreviousStalls
                | ((access & AccessDataRead) * (PipelineHazards.DataWrite | PipelineHazards.Branch));
            instruction.OlderStalls = timing.OlderStalls;
            instruction.Hazards = timing.Hazards | (access & AccessDataWrite);
            instruction.Target = NoTarget;
            return true;
        }
        if (!IsSpecializedExtension(extension, out bool register) || timing.Cycles == 0
            || timing.Has(TimingTraits.Flush) || timing.Has(TimingTraits.TargetFetch))
        {
            return false;
        }
        instruction.Kind = register ? BlockInstructionKind.ExtendedRegister : BlockInstructionKind.ExtendedImmediate6;
        instruction.Opcode = extension;
        instruction.HandlerOffset = 2;
        instruction.Cycles = timing.Cycles;
        instruction.PreviousStalls = timing.PreviousStalls;
        instruction.OlderStalls = timing.OlderStalls;
        instruction.Hazards = timing.Hazards;
        return true;
    }

    /// <summary>
    /// Ra = Rb op imm16 (extension groups 0x04 and 0x14) on registers other
    /// than SR and PC, with a defined operation other than store, as the
    /// specialized forms: it accesses no memory.
    /// </summary>
    private static bool IsExtendedImmediate16(ushort extension)
    {
        int group = (extension & 0x01f0) >> 4;
        int ra = ((extension >> 9) & 7) | ((extension >> 5) & 8);
        int rb = extension & 15;
        return group is 0x04 or 0x14 && ra is not (SrIndex or PcIndex) && rb is not (SrIndex or PcIndex)
            && (extension >> 12) is not (0x5 or 0x7 or >= 0xd);
    }

    /// <summary>
    /// Extended push or pop of R8-R15 (extension bits 8-4 = 2) through a stack
    /// pointer in R0-R5: neither SR nor PC changes.
    /// </summary>
    private static bool IsExtendedStackOperation(ushort extension)
    {
        return ((extension & 0x01f0) >> 4) == 0x02 && (extension & 15) < SrIndex;
    }

    /// <summary>
    /// Push or pop of at least one of R0-R5 through a stack pointer in R0-R5:
    /// neither reads nor writes SR or PC, so the block's program counter
    /// stays valid. Pops of SR and PC (retf, reti) are returns.
    /// </summary>
    private static bool IsGeneralRegisterStackOperation(ushort op, InstructionForm form)
    {
        int count = (op >> 3) & 7;
        int register = (op >> 9) & 7;
        int stackPointer = op & 7;
        if (count == 0 || stackPointer >= SrIndex)
        {
            return false;
        }
        return form switch
        {
            // push rA, rA-1, ... rA-count+1
            InstructionForm.Push => register < SrIndex && register - count + 1 >= 0,
            // pop rA+1 ... rA+count
            InstructionForm.PopOrReturn => register + count < SrIndex,
            _ => false
        };
    }

    /// <summary>
    /// The data accesses a block instruction always makes: memory-operand
    /// forms read unless they store; stores write, and so do the store forms
    /// of operations that produce a result. Pushes and calls write; pops and
    /// returns read.
    /// </summary>
    internal static uint BlockInstructionAccess(ushort op, InstructionForm form)
    {
        if (form == InstructionForm.Jump)
        {
            // Jumps exist for every operation code, store included.
            return 0;
        }
        if (form == InstructionForm.Push || IsCall(op))
        {
            return AccessDataWrite;
        }
        if (form == InstructionForm.PopOrReturn)
        {
            return AccessDataRead;
        }
        if (IsDirectBitOperation(op) || (IsBitOperation(op) && (op & 0x0100) != 0))
        {
            // All but the test write the word back.
            return (op & 0x30) != 0 ? AccessDataRead | AccessDataWrite : AccessDataRead;
        }
        int operation = op >> 12;
        uint access = 0;
        bool memoryOperand = form is InstructionForm.AluBpOffset or InstructionForm.AluDirect6
            or InstructionForm.AluIndirect or InstructionForm.AluDirect16;
        if (memoryOperand && operation != 0xd)
        {
            access |= AccessDataRead;
        }
        if (operation == 0xd)
        {
            access |= AccessDataWrite;
        }
        else if (form == InstructionForm.AluStoreDirect16 && operation is not (0x4 or 0xc or 0x5 or 0x7))
        {
            access |= AccessDataWrite;
        }
        return access;
    }

    /// <summary>For tests: whether an opcode can be part of a block, and the data accesses its timing assumes.</summary>
    internal static bool TryGetBlockAccess(ushort op, out uint access)
    {
        access = BlockInstructionAccess(op, ClassifyInstruction(op));
        return TryDecodeBlockInstruction(op, out _, out _);
    }

    /// <summary>For tests: the data accesses the last instruction run instruction by instruction made.</summary>
    internal uint LastDataAccess => _instructionAccess & (AccessDataRead | AccessDataWrite);

    /// <summary>Dependency stalls of an instruction given the hazards one and two instructions back.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Stalls(in DecodedInstruction instruction, uint previous, uint older)
    {
        uint dependencies = (previous & instruction.PreviousStalls) | (older & instruction.OlderStalls);
        // Multiplier results read right after the multiply wait a second cycle.
        return (dependencies != 0 ? 1 : 0)
            + ((previous & instruction.PreviousStalls & PipelineHazards.Multiply) != 0 ? 1 : 0);
    }

    /// <summary>
    /// Run a block, or its prefix up to an instruction that accessed the bus
    /// or a taken jump. Returns the next program counter;
    /// <paramref name="lastCycles"/> is the cost of the last instruction run.
    /// </summary>
    /// <remarks>
    /// Per instruction only the handler call, its cycles and the bus check
    /// remain. Instruction counts, the cost of a taken branch and the
    /// pipeline state left behind are settled when the block stops; nothing
    /// reads them in between.
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private uint ExecuteBlock(DecodedBlock block, uint pc, out int lastCycles, out int executed)
    {
        ref CpuState state = ref _state;
        uint entryPrevious = state.PipelineHazards;
        uint entryOlder = state.PipelineOlderHazards;
        DecodedInstruction[] instructions = block.Instructions;
        _busAccess = false;
        _leaveBlock = false;
        _instructionAccess = 0;
        // The first two instructions stall on those before the block; the
        // stalls inside it are in the decoded cycles. Both are known now.
        ref readonly DecodedInstruction first = ref instructions[0];
        int stall = Stalls(in first, entryPrevious, entryOlder);
        int nextStall = instructions.Length > 1
            ? Stalls(in instructions[1], first.Hazards, first.Flushes ? 0 : entryPrevious)
            : 0;
        int cycles = 0;
        int index = 0;
        while (index < instructions.Length)
        {
            ref readonly DecodedInstruction instruction = ref instructions[index];
            cycles = instruction.Cycles + stall;
            stall = nextStall;
            nextStall = 0;
            pc = ExecuteBlockInstruction(in instruction, (pc + instruction.HandlerOffset) & ProgramCounterMask);
            PendingCycles += cycles;
            index++;
            if (_busAccess)
            {
                // The access may have processed an edge, changed interrupt
                // lines or the clock, or stopped the run. Continue only where
                // the run loop would find nothing to do after this instruction.
                // A taken jump or an unpredicted return leaves the block.
                if ((_instructionAccess & AccessBranchTaken) != 0 || _leaveBlock || StopRequested || ClockChangePending
                    || PendingCycles + block.RemainingMaximumCycles[index] >= EventCycleBudget || InterruptAcceptable())
                {
                    break;
                }
                _busAccess = false;
            }
        }

        if ((_instructionAccess & AccessBranchTaken) != 0)
        {
            // The block stopped at a taken jump: three more cycles and a flush.
            cycles += 3;
            PendingCycles += 3;
            state.PipelineHazards = 0;
            state.PipelineOlderHazards = 0;
        }
        else if (instructions[index - 1].Flushes)
        {
            // A final call or return: its cycles include the flush.
            state.PipelineHazards = 0;
            state.PipelineOlderHazards = 0;
        }
        else
        {
            state.PipelineHazards = instructions[index - 1].Hazards;
            state.PipelineOlderHazards = index >= 2 ? instructions[index - 2].Hazards : entryPrevious;
        }
        InstructionCount += (ulong)index;
        RomInstructionCount += (ulong)index * block.RomInstruction;
        SettleBlockEnd(in instructions[index - 1], ref cycles);
        lastCycles = cycles;
        executed = index;
        return pc;
    }
}
