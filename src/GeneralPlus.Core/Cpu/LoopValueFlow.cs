// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Proves that a recorded loop iteration depends on its counter words only
/// by adding constants to them, so that every later iteration repeats it
/// with each counter advanced by the same amount.
/// </summary>
/// <remarks>
/// <para>
/// Each register, status bit and written word carries a flow: identical in
/// every iteration (clean), a counter's starting value plus a constant, or
/// varying. Counter words start as their own counter flow. The iteration is
/// replayed instruction by instruction from its recorded data accesses,
/// propagating flows. Adding or subtracting a clean value keeps a counter
/// flow; every other operation on a non-clean value makes it vary. The proof
/// fails as soon as a non-clean value decides a branch, forms an address or
/// the code segment, reaches the program counter or is written to a hardware
/// register, and at the end unless every register and status bit is clean,
/// every written word is clean, its own counter flow or written before it is
/// read, and every counter ends as its own counter flow.
/// </para>
/// <para>
/// By induction, an iteration starting with the counters advanced then
/// executes the same instructions with the same clean values: control flow
/// and addresses depend only on clean values. So it ends with every counter
/// advanced by the same constant and all else unchanged.
/// A word the iteration writes before reading cannot affect it; it may hold
/// another value after skipped iterations, but at least one iteration runs
/// normally after every skip and rewrites it before the next edge.
/// </para>
/// <para>
/// Only the base ALU forms, conditional jumps, calls, gotos, returns, pushes,
/// pops and data-segment moves are modelled. Any other instruction is allowed
/// only while every register and status bit is clean and it reads no
/// non-clean word; its writes are then clean. Instruction fetches are not
/// accesses: iterations that execute RAM are not analysed.
/// </para>
/// </remarks>
internal sealed partial class LoopValueFlow
{
    private const int StackPointer = 0;
    private const int BasePointer = 5;
    private const int StatusRegister = 6;
    private const int ProgramCounter = 7;
    private const ushort ArithmeticFlags = (ushort)(UnspCpu.Negative | UnspCpu.Zero | UnspCpu.Sign | UnspCpu.Carry);
    private const ushort LogicFlags = (ushort)(UnspCpu.Negative | UnspCpu.Zero);
    private const ushort DataSegment = 0xfc00;
    private const ushort CodeSegment = 0x003f;

    // Reused for every iteration analysed: loop fast-forward runs the proof
    // at every edge it skips to, many times per frame.
    private readonly Flow[] _registers = new Flow[8];
    private readonly LoopAddressMap<Flow> _memory = new();
    // Whether the first access of each address in the iteration is a write.
    private readonly LoopAddressMap<bool> _firstAccessWrites = new();
    private readonly List<uint> _counters = new();

    /// <summary>Finds the iteration's first access to each address, for <see cref="WrittenBeforeRead"/>.</summary>
    /// <param name="accesses">The iteration's data accesses, in order.</param>
    public void FindFirstAccesses(ReadOnlySpan<LoopAccess> accesses)
    {
        _firstAccessWrites.Clear();
        foreach (LoopAccess access in accesses)
        {
            _firstAccessWrites.TryAdd(access.Address, access.Write);
        }
    }

    /// <summary>Whether the first access to the address, as last found by <see cref="FindFirstAccesses"/>, is a write.</summary>
    public bool WrittenBeforeRead(uint address)
    {
        return _firstAccessWrites.TryGetValue(address, out bool write) && write;
    }

    /// <summary>Whether the iteration changes the counter words only by adding constants to them.</summary>
    /// <param name="instructions">The executed instructions, in order.</param>
    /// <param name="accesses">Their data accesses: RAM reads, register reads and writes below 0x8000.</param>
    /// <param name="counters">The changed words the iteration reads before writing.</param>
    public bool Proves(ReadOnlySpan<LoopInstruction> instructions, ReadOnlySpan<LoopAccess> accesses,
        ReadOnlySpan<uint> counters)
    {
        FindFirstAccesses(accesses);
        Array.Clear(_registers);
        _memory.Clear();
        _counters.Clear();
        _counters.AddRange(counters);
        foreach (LoopInstruction instruction in instructions)
        {
            // Fetches from RAM would be indistinguishable from data reads.
            if (instruction.Address < 0x7000)
            {
                return false;
            }
            ReadOnlySpan<LoopAccess> made = accesses.Slice(instruction.FirstAccess, instruction.AccessCount);
            if (!Step(instruction.Opcode, made) || (Status.Mask & CodeSegment) != 0)
            {
                return false;
            }
        }
        return Finished();
    }

    private ref Flow Status => ref _registers[StatusRegister];

    private bool Finished()
    {
        for (int register = 0; register < ProgramCounter; register++)
        {
            if (!_registers[register].IsClean)
            {
                return false;
            }
        }
        foreach (uint address in _memory.Addresses)
        {
            _memory.TryGetValue(address, out Flow flow);
            if (!flow.IsClean && !WrittenBeforeRead(address) && !(flow == Flow.Of(address) && _counters.Contains(address)))
            {
                return false;
            }
        }
        foreach (uint counter in _counters)
        {
            if (!_memory.TryGetValue(counter, out Flow flow) || flow != Flow.Of(counter))
            {
                return false;
            }
        }
        return true;
    }

    private bool Step(ushort op, ReadOnlySpan<LoopAccess> accesses)
    {
        if (op is 0 or 0xffff)
        {
            return Unmodelled(accesses);
        }
        int group = op >> 12;
        int registerA = (op >> 9) & 7;
        int mode = (op >> 6) & 7;
        if (group == 0xf)
        {
            return StepGroup15(op, accesses);
        }
        if (registerA == ProgramCounter && mode < 2)
        {
            // A conditional relative jump: only the flags its condition reads matter.
            return accesses.IsEmpty && (Status.Mask & UnspCpu.JumpConditionFlags(group)) == 0;
        }
        if (group == 0xe)
        {
            return Unmodelled(accesses);
        }
        return StepAlu(op, accesses);
    }

    private bool StepGroup15(ushort op, ReadOnlySpan<LoopAccess> accesses)
    {
        if ((op & 0xf3c0) == 0xf040)
        {
            return StepCall(accesses);
        }
        if ((op & 0xf1e7) == 0xf161)
        {
            // CALL MR: the target comes from R3 and R4.
            return _registers[3].IsClean && _registers[4].IsClean && StepCall(accesses);
        }
        if ((op & 0xffc0) == 0xfe80)
        {
            return accesses.IsEmpty;
        }
        if ((op & 0xffc0) == 0xfec0)
        {
            return accesses.IsEmpty && _registers[3].IsClean && _registers[4].IsClean;
        }
        if ((op & 0xffc0) == 0xfe00)
        {
            // ds = imm6
            Status = Status with { Mask = (ushort)(Status.Mask & ~DataSegment) };
            return accesses.IsEmpty;
        }
        if ((op & 0xf1f8) == 0xf020)
        {
            // r = ds
            return accesses.IsEmpty && SetRegister(op & 7, (Status.Mask & DataSegment) != 0 ? Flow.Varies : Flow.Clean);
        }
        if ((op & 0xf1f8) == 0xf028)
        {
            // ds = r
            ushort segment = _registers[op & 7].IsClean ? (ushort)0 : DataSegment;
            Status = Status with { Mask = (ushort)((Status.Mask & ~DataSegment) | segment) };
            return accesses.IsEmpty;
        }
        return Unmodelled(accesses);
    }

    /// <summary>A call pushes PC, then SR, at the stack pointer.</summary>
    private bool StepCall(ReadOnlySpan<LoopAccess> accesses)
    {
        if (!_registers[StackPointer].IsClean || accesses.Length != 2 || !accesses[0].Write || !accesses[1].Write)
        {
            return false;
        }
        return Store(accesses[0].Address, Flow.Clean) && Store(accesses[1].Address, Status);
    }

    private bool StepAlu(ushort op, ReadOnlySpan<LoopAccess> accesses)
    {
        int operation = op >> 12;
        int registerA = (op >> 9) & 7;
        int mode = (op >> 6) & 7;
        int n = (op >> 3) & 7;
        int registerB = op & 7;
        int form = (mode << 4) | operation;
        if (form == 0x2d)
        {
            return StepPush(registerA, n, registerB, accesses);
        }
        if (form == 0x29)
        {
            // RETI also restores interrupt state.
            return op == 0x9a98 ? Unmodelled(accesses) : StepPop(registerA, n, registerB, accesses);
        }
        // Undefined operations, the undefined mode and the shifts and rotates,
        // which also use the CPU's shift context, are not modelled.
        if (operation is 5 or 7 || mode is 2 or 5 or 6 || (mode == 4 && n >= 4))
        {
            return Unmodelled(accesses);
        }

        Flow left = _registers[registerA];
        Flow right = Flow.Clean;
        bool memoryResult = false;
        bool readsMemory = operation != 13;
        switch (mode)
        {
            case 0:
                // [bp+imm6]
                if (!_registers[BasePointer].IsClean)
                {
                    return false;
                }
                break;
            case 1:
                // imm6
                readsMemory = false;
                break;
            case 3:
                // [r], [r--], [r++], [++r], with or without ds:
                if (!_registers[registerB].IsClean || ((n & 4) != 0 && (Status.Mask & DataSegment) != 0))
                {
                    return false;
                }
                break;
            case 4:
                switch (n)
                {
                    case 0:
                        right = _registers[registerB];
                        readsMemory = false;
                        break;
                    case 1:
                        left = _registers[registerB];
                        readsMemory = false;
                        break;
                    case 2:
                        left = _registers[registerB];
                        break;
                    default:
                        // [imm16] = rB op rA
                        left = _registers[registerB];
                        right = _registers[registerA];
                        readsMemory = false;
                        memoryResult = true;
                        break;
                }
                break;
        }

        if (operation == 13)
        {
            // Store: the left operand to the effective address.
            return Written(accesses, left);
        }
        if (readsMemory)
        {
            if (accesses.Length > 1 || (accesses.Length == 1 && accesses[0].Write))
            {
                return false;
            }
            right = accesses.Length == 1 ? Read(accesses[0].Address) : Flow.Clean;
        }
        else if (!memoryResult && !accesses.IsEmpty)
        {
            return false;
        }

        bool usesLeft = operation is not (6 or 9);
        bool usesCarry = operation is 1 or 3;
        bool carryVaries = (Status.Mask & UnspCpu.Carry) != 0;
        bool varies = (usesLeft && !left.IsClean) || !right.IsClean || (usesCarry && carryVaries);
        Flow result = operation switch
        {
            9 => right,
            0 or 1 => Add(left, right, usesCarry && carryVaries),
            2 or 3 => Subtract(left, right, usesCarry && carryVaries),
            _ => varies ? Flow.Varies : Flow.Clean
        };
        if (registerA != ProgramCounter)
        {
            ushort written = operation <= 4 ? ArithmeticFlags : LogicFlags;
            Status = Status with { Mask = (ushort)((Status.Mask & ~written) | (varies ? written : 0)) };
        }
        if (operation is 4 or 12)
        {
            // Compare and test set only the flags.
            return true;
        }
        return memoryResult ? Written(accesses, result) : SetRegister(registerA, result);
    }

    /// <summary>Push rA, rA-1, … to [rB], each at the stack pointer before it decrements.</summary>
    private bool StepPush(int registerA, int count, int stack, ReadOnlySpan<LoopAccess> accesses)
    {
        if (!_registers[stack].IsClean || accesses.Length != count || registerA + 1 < count)
        {
            return false;
        }
        for (int index = 0; index < count; index++)
        {
            if (!accesses[index].Write)
            {
                return false;
            }
            if (!Store(accesses[index].Address, _registers[registerA - index]))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Pop rA+1, rA+2, … from [rB], one register at a time.</summary>
    private bool StepPop(int registerA, int count, int stack, ReadOnlySpan<LoopAccess> accesses)
    {
        if (accesses.Length != count || registerA + count > ProgramCounter)
        {
            return false;
        }
        for (int index = 0; index < count; index++)
        {
            // Each pop uses the pointer as it stands: an earlier pop of the
            // same instruction may have loaded the pointer register itself.
            if (!_registers[stack].IsClean || accesses[index].Write || !SetRegister(registerA + 1 + index, Read(accesses[index].Address)))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>An instruction outside the model, allowed while nothing it could read varies.</summary>
    private bool Unmodelled(ReadOnlySpan<LoopAccess> accesses)
    {
        for (int register = 0; register < ProgramCounter; register++)
        {
            if (!_registers[register].IsClean)
            {
                return false;
            }
        }
        foreach (LoopAccess access in accesses)
        {
            if (access.Write)
            {
                Store(access.Address, Flow.Clean);
            }
            else if (!Read(access.Address).IsClean)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>A store of one value: at most one write, none when the address is not observed (flash).</summary>
    private bool Written(ReadOnlySpan<LoopAccess> accesses, Flow value)
    {
        if (accesses.Length > 1 || (accesses.Length == 1 && !accesses[0].Write))
        {
            return false;
        }
        return accesses.Length == 0 || Store(accesses[0].Address, value);
    }

    /// <summary>Records a written word; a hardware register must receive the same value in every iteration.</summary>
    private bool Store(uint address, Flow value)
    {
        if (address >= 0x7000 && !value.IsClean)
        {
            return false;
        }
        _memory.Set(address, value);
        return true;
    }

    private bool SetRegister(int register, Flow value)
    {
        if (register == ProgramCounter && !value.IsClean)
        {
            return false;
        }
        _registers[register] = value;
        return true;
    }

    /// <summary>
    /// The flow of a word read: what the iteration last wrote there, a
    /// counter's own flow, or clean. Registers that change only at edges
    /// read the same in every iteration.
    /// </summary>
    private Flow Read(uint address)
    {
        if (_memory.TryGetValue(address, out Flow flow))
        {
            return flow;
        }
        return _counters.Contains(address) ? Flow.Of(address) : Flow.Clean;
    }

    private static Flow Add(Flow left, Flow right, bool carryVaries)
    {
        if (carryVaries)
        {
            return Flow.Varies;
        }
        if (left.IsClean && right.IsClean)
        {
            return Flow.Clean;
        }
        if (left.IsCounter && right.IsClean)
        {
            return left;
        }
        return right.IsCounter && left.IsClean ? right : Flow.Varies;
    }

    private static Flow Subtract(Flow left, Flow right, bool carryVaries)
    {
        if (carryVaries)
        {
            return Flow.Varies;
        }
        if (left.IsClean && right.IsClean)
        {
            return Flow.Clean;
        }
        return left.IsCounter && right.IsClean ? left : Flow.Varies;
    }
}
