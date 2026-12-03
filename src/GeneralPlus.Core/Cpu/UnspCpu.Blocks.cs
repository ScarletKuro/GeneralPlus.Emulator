// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.CompilerServices;

namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Block execution: straight runs of simple instructions from read-only code
/// are decoded once and then executed without the per-instruction checks of
/// the run loop. The instruction-by-instruction path stays the reference and
/// handles everything a block cannot.
/// </summary>
/// <remarks>
/// <para>
/// A block holds specialized ALU forms and conditional jumps, and ends at an
/// unconditional jump or at the first other instruction. Their memory
/// accesses are fixed by the opcode and none changes the register bank or the
/// interrupt state. The block follows the fall-through path of its jumps and
/// is left where one is taken, so dependency stalls between instructions of
/// the block are resolved when it is decoded. The first two instructions
/// depend on the instructions before the block and are timed when it runs.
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
    private const int BlockCacheSize = 4096;
    private const int MaximumBlockLength = 32;
    private const int AlwaysCondition = 14;

    private readonly DecodedBlock?[] _blockCache = new DecodedBlock?[BlockCacheSize];

    // Set by the memory paths that go through the bus and by taken jumps in
    // blocks; a block checks whether to stop after the instruction that did so.
    private bool _busAccess;

    /// <summary>Forget decoded blocks: the code they were decoded from may have changed.</summary>
    internal void InvalidateDecodedBlocks()
    {
        Array.Clear(_blockCache);
    }

    /// <summary>Whether a pending interrupt would be accepted after the next instruction.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool InterruptAcceptable()
    {
        uint pending = State.PendingInterrupts;
        return pending != 0 && (pending & AcceptableInterruptLines()) != 0;
    }

    /// <summary>Whether blocks may run now: no wait-state model or loop recording.</summary>
    private bool BlocksAllowed
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => MemoryWaitCycles is null && !ObserveEveryInstruction && DirectRamWrites;
    }

    /// <summary>The block starting at an address, decoding it on first use; null where none can start.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private DecodedBlock? FindBlock(uint pc)
    {
        int slot = (int)(pc % BlockCacheSize);
        DecodedBlock? block = _blockCache[slot];
        if (block is null || block.Start != pc)
        {
            block = DecodeBlock(pc);
            _blockCache[slot] = block;
        }
        return block.Instructions.Length == 0 ? null : block;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private DecodedBlock DecodeBlock(uint start)
    {
        uint regionEnd;
        // An empty boot region (independent boot) traps instead.
        if (start - BootRomStart < BootRomEnd - BootRomStart && _directRam is not null && !TrapEmptyBootRegion)
        {
            regionEnd = BootRomEnd;
        }
        else if (start - FlashWindowStart < FlashWindowEnd - FlashWindowStart && _directFlash is not null)
        {
            regionEnd = FlashWindowEnd;
        }
        else
        {
            return new DecodedBlock(start, [], [0], 0);
        }

        var instructions = new List<DecodedInstruction>();
        uint pc = start;
        while (instructions.Count < MaximumBlockLength && pc < regionEnd)
        {
            ushort op = ReadMemory(pc);
            DecodedInstruction instruction;
            int words;
            if (op == 0xff80)
            {
                if (pc + 1 >= regionEnd || !TryDecodeExtendedBlockInstruction(ReadMemory(pc + 1), out instruction))
                {
                    break;
                }
                words = 2;
            }
            else if (!TryDecodeBlockInstruction(op, out instruction, out words))
            {
                break;
            }
            if (pc + (uint)words > regionEnd)
            {
                break;
            }
            instructions.Add(instruction);
            pc += (uint)words;
            if (ClassifyInstruction(op) == InstructionForm.Jump && (op >> 12) == AlwaysCondition)
            {
                // Conditional jumps continue the block on their fall-through path.
                break;
            }
        }
        if (instructions.Count == 0)
        {
            return new DecodedBlock(start, [], [0], 0);
        }

        DecodedInstruction[] decoded = instructions.ToArray();
        // Stalls on instructions of the block itself are known now.
        for (int index = 2; index < decoded.Length; index++)
        {
            ref DecodedInstruction instruction = ref decoded[index];
            instruction.Cycles += Stalls(in instruction, decoded[index - 1].Hazards, decoded[index - 2].Hazards);
        }
        var remaining = new int[decoded.Length + 1];
        // A taken branch costs three more cycles. One taken earlier skips the
        // instructions after it, which take at least as many.
        remaining[decoded.Length] = 3;
        for (int index = decoded.Length - 1; index >= 0; index--)
        {
            // Entry-dependent stalls are at most two cycles each.
            remaining[index] = remaining[index + 1] + decoded[index].Cycles + (index < 2 ? 2 : 0);
        }
        return new DecodedBlock(start, decoded, remaining, start >= FlashWindowStart ? 1UL : 0UL);
    }

    /// <summary>
    /// Decode one instruction a block may hold: a specialized ALU form or a
    /// jump, with fixed cycles and no pipeline flush.
    /// </summary>
    private static bool TryDecodeBlockInstruction(ushort op, out DecodedInstruction instruction, out int words)
    {
        instruction = default;
        words = 1;
        InstructionForm form = ClassifyInstruction(op);
        bool simple = form is InstructionForm.Jump or InstructionForm.AluBpOffset or InstructionForm.AluImmediate6
            or InstructionForm.AluRegister or InstructionForm.AluImmediate16 or InstructionForm.AluDirect16
            or InstructionForm.AluStoreDirect16 or InstructionForm.AluIndirect or InstructionForm.AluDirect6
            // Control group 0: DS moves, FR reads and MUL change registers
            // only. FR writes change the register bank and interrupt state.
            || (form == InstructionForm.ControlGroup && ((op >> 6) & 7) == 0 && (op & 0xf1f8) != 0xf038);
        InstructionTiming timing = BaseTimings[op];
        if (!simple || op == 0xff80 || UsesProgramCounterRegisters(op) || timing.Cycles == 0
            || timing.Has(TimingTraits.Flush) || timing.Has(TimingTraits.TargetFetch))
        {
            return false;
        }
        if (form is InstructionForm.AluImmediate16 or InstructionForm.AluDirect16 or InstructionForm.AluStoreDirect16)
        {
            words = 2;
        }

        uint access = BlockInstructionAccess(op, form);
        instruction.Kind = form switch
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
        instruction.Hazards = timing.Hazards | (access & AccessDataWrite);
        return true;
    }

    /// <summary>
    /// Decode an extended instruction (0xff80 and its extension word) a block
    /// may hold: the specialized register and IM6 forms, which access no
    /// memory. As the Extended handler does, timing comes from the extension.
    /// </summary>
    private static bool TryDecodeExtendedBlockInstruction(ushort extension, out DecodedInstruction instruction)
    {
        instruction = default;
        InstructionTiming timing = ExtendedTimings[extension];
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
    /// The data accesses a block instruction always makes: memory-operand
    /// forms read unless they store; stores write, and so do the store forms
    /// of operations that produce a result.
    /// </summary>
    internal static uint BlockInstructionAccess(ushort op, InstructionForm form)
    {
        if (form == InstructionForm.Jump)
        {
            // Jumps exist for every operation code, store included.
            return 0;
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
        CpuState state = State;
        uint entryPrevious = state.PipelineHazards;
        uint entryOlder = state.PipelineOlderHazards;
        DecodedInstruction[] instructions = block.Instructions;
        _busAccess = false;
        _instructionAccess = 0;
        int cycles = 0;
        int index = 0;
        while (index < instructions.Length)
        {
            ref readonly DecodedInstruction instruction = ref instructions[index];
            cycles = instruction.Cycles;
            if (index < 2)
            {
                // Stalls on instructions before the block.
                uint previous = index == 0 ? entryPrevious : instructions[0].Hazards;
                uint older = index == 0 ? entryOlder : entryPrevious;
                cycles += Stalls(in instruction, previous, older);
            }
            pc = ExecuteBlockInstruction(in instruction, (pc + instruction.HandlerOffset) & ProgramCounterMask);
            PendingCycles += cycles;
            index++;
            if (_busAccess)
            {
                // The access may have processed an edge, changed interrupt
                // lines or the clock, or stopped the run. Continue only where
                // the run loop would find nothing to do after this instruction.
                // A taken jump leaves the block.
                if ((_instructionAccess & AccessBranchTaken) != 0 || StopRequested || ClockChangePending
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
        else
        {
            state.PipelineHazards = instructions[index - 1].Hazards;
            state.PipelineOlderHazards = index >= 2 ? instructions[index - 2].Hazards : entryPrevious;
        }
        InstructionCount += (ulong)index;
        RomInstructionCount += (ulong)index * block.RomInstruction;
        state.CycleBudget = -cycles;
        _deferInterruptSample = false;
        lastCycles = cycles;
        executed = index;
        return pc;
    }
}
