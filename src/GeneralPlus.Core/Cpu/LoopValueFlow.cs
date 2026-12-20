// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Proves that a recorded loop iteration depends on its changed words only
/// by adding constants to them (counters) or by exclusive-or with constants
/// (toggles), so that every later iteration repeats it with each counter
/// advanced and each toggle flipped by the same amount.
/// </summary>
/// <remarks>
/// <para>
/// Each register, status bit and written word carries a flow: identical in
/// every iteration (clean), a changed word's starting value plus a constant
/// (counter) or exclusive-or a constant (toggle), or varying in some bits.
/// Changed words start as their own starting value. The iteration is
/// replayed instruction by instruction from its recorded data accesses,
/// propagating flows. Adding or subtracting a clean value keeps a counter;
/// an exclusive-or with a clean value keeps a toggle, whose value differs
/// between iterations only in the bits the word toggles. AND and OR with a
/// constant keep or clear the varying bits; a value with none left is clean.
/// Every other operation on a non-clean value makes it vary. The proof
/// fails as soon as a non-clean value decides a branch, forms an address or
/// the code segment, reaches the program counter or is written to a hardware
/// register other than a latch, and at the end unless every register and
/// status bit is clean, every written word is clean, its own counter or
/// toggle, or written before it is read, and every changed word ends as its
/// own counter or toggle.
/// </para>
/// <para>
/// By induction, an iteration starting with the counters advanced and the
/// toggles flipped then executes the same instructions with the same clean
/// values: control flow and addresses depend only on clean values. So it
/// ends with every counter advanced and every toggle flipped by the same
/// constant and all else unchanged.
/// A word the iteration writes before reading cannot affect it; it may hold
/// another value after skipped iterations, but at least one iteration runs
/// normally after every skip and rewrites it before the next edge.
/// </para>
/// <para>
/// Latched ports (I/O ports whose pins drive nothing modelled), laid out by
/// the chip as <see cref="LatchedPort"/>s, store a write to the data register
/// in the data word and in the latch, and reads of the data register or the
/// port's key-change latch return the latch in output bits and edge-stable
/// pins elsewhere: such a read varies at most in the bits the latch varies in.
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
    private readonly LoopAddressMap<Flow> _memory;
    // Whether the first access of each address in the iteration is a write.
    private readonly LoopAddressMap<bool> _firstAccessWrites;
    // Words from here up are hardware registers, not RAM.
    private readonly uint _ramEnd;
    // The changed words with the bits each flips per iteration, latched
    // ports, and the changed words proven toggles.
    private readonly List<(uint Address, ushort ToggleMask)> _changed = new();
    private readonly List<LatchedPort> _ports = new();
    private readonly List<uint> _toggled = new();
    // Changed words whose starting value an exclusive-or narrowed to the bits
    // they toggle: sound only if each ends as its own toggle.
    private readonly List<uint> _assumedToggles = new();
    private Func<uint, ushort>? _operands;

    /// <summary>Creates the analysis for a chip's memory layout.</summary>
    /// <param name="layout">Where RAM ends and the hardware registers below the boot ROM lie.</param>
    public LoopValueFlow(UnspMemoryLayout layout)
    {
        _ramEnd = layout.RamEnd;
        _memory = new(layout.BootRomStart);
        _firstAccessWrites = new(layout.BootRomStart);
    }

    /// <summary>Finds the iteration's first access to each address, for <see cref="WrittenBeforeRead"/>.</summary>
    /// <param name="accesses">The iteration's data accesses, in order.</param>
    /// <param name="ports">Ports whose data register accesses also access their latch.</param>
    public void FindFirstAccesses(ReadOnlySpan<LoopAccess> accesses, ReadOnlySpan<LatchedPort> ports)
    {
        _ports.Clear();
        _ports.AddRange(ports);
        _firstAccessWrites.Clear();
        foreach (LoopAccess access in accesses)
        {
            _firstAccessWrites.TryAdd(access.Address, access.Write);
            if (TryFindPort(access.Address, out LatchedPort port))
            {
                if (access.Address == port.Data)
                {
                    _firstAccessWrites.TryAdd(port.Latch, access.Write);
                }
                else if (access.Address == port.KeyLatch)
                {
                    // Reading the key latch reads the port as its data register does.
                    _firstAccessWrites.TryAdd(port.Latch, false);
                }
            }
        }
    }

    /// <summary>Whether the first access to the address, as last found by <see cref="FindFirstAccesses"/>, is a write.</summary>
    public bool WrittenBeforeRead(uint address)
    {
        return _firstAccessWrites.TryGetValue(address, out bool write) && write;
    }

    /// <summary>Whether the iteration changes the changed words only as counters or toggles.</summary>
    /// <param name="instructions">The executed instructions, in order.</param>
    /// <param name="accesses">Their data accesses: RAM reads, register reads and writes below the boot ROM.</param>
    /// <param name="changed">
    /// The changed words the iteration reads before writing, each with the
    /// bits it changed in (its start exclusive-or its end).
    /// </param>
    /// <param name="ports">Ports whose data registers store into their latch; see the remarks.</param>
    /// <param name="operands">Reads the word after an instruction (its immediate), or null when they are not known.</param>
    public bool Proves(ReadOnlySpan<LoopInstruction> instructions, ReadOnlySpan<LoopAccess> accesses,
        ReadOnlySpan<(uint Address, ushort ToggleMask)> changed, ReadOnlySpan<LatchedPort> ports,
        Func<uint, ushort>? operands = null)
    {
        _operands = operands;
        FindFirstAccesses(accesses, ports);
        Array.Clear(_registers);
        _memory.Clear();
        _changed.Clear();
        _changed.AddRange(changed);
        _toggled.Clear();
        _assumedToggles.Clear();
        foreach (LoopInstruction instruction in instructions)
        {
            // Fetches from RAM would be indistinguishable from data reads.
            if (instruction.Address < _ramEnd)
            {
                return false;
            }
            ReadOnlySpan<LoopAccess> made = accesses.Slice(instruction.FirstAccess, instruction.AccessCount);
            if (!Step(instruction, made) || (Status.Mask & CodeSegment) != 0)
            {
                return false;
            }
        }
        return Finished();
    }

    /// <summary>Whether a changed word proven by the last <see cref="Proves"/> is a toggle rather than a counter.</summary>
    public bool Toggled(uint address)
    {
        return _toggled.Contains(address);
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
            // A latched data word is never read back: reads return the latch.
            if (!flow.IsClean && !WrittenBeforeRead(address) && !IsLatchedDataRegister(address)
                && !(OwnChange(address, flow) && IsChanged(address)))
            {
                return false;
            }
        }
        foreach ((uint address, _) in _changed)
        {
            if (!_memory.TryGetValue(address, out Flow flow) || !OwnChange(address, flow))
            {
                return false;
            }
            if (flow.Kind == FlowKind.Toggle)
            {
                _toggled.Add(address);
            }
        }
        // A counter's carries reach bits one iteration did not change.
        foreach (uint address in _assumedToggles)
        {
            if (!_toggled.Contains(address))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Whether a word ends as its own counter or toggle.</summary>
    private static bool OwnChange(uint address, Flow flow)
    {
        return flow.Word == address + 1 && flow.Kind is FlowKind.Counter or FlowKind.Toggle;
    }

    private bool Step(LoopInstruction instruction, ReadOnlySpan<LoopAccess> accesses)
    {
        ushort op = instruction.Opcode;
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
        return StepAlu(op, instruction.Address, accesses);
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

    private bool StepAlu(ushort op, uint address, ReadOnlySpan<LoopAccess> accesses)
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
        // The right operand when it is an immediate.
        int constant = -1;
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
                constant = op & 0x3f;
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
                        // rA = rB op imm16
                        left = _registers[registerB];
                        readsMemory = false;
                        constant = _operands is { } read ? read(address + 1) : -1;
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
            8 => Xor(left, right),
            10 => Or(left, right, constant),
            11 or 12 => And(left, right, constant),
            _ => varies ? Flow.Varies : Flow.Clean
        };
        if (registerA != ProgramCounter)
        {
            ushort written = operation <= 4 ? ArithmeticFlags : LogicFlags;
            // The logic flags follow the result, which a mask may have made clean.
            bool flagsVary = operation is 8 or 10 or 11 or 12 ? !result.IsClean : varies;
            Status = Status with { Mask = (ushort)((Status.Mask & ~written) | (flagsVary ? written : 0)) };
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

    /// <summary>
    /// Records a written word; a hardware register other than a latch must
    /// receive the same value in every iteration. A latched data register
    /// also stores into its latch.
    /// </summary>
    private bool Store(uint address, Flow value)
    {
        bool inPort = TryFindPort(address, out LatchedPort port);
        bool data = inPort && address == port.Data;
        bool latch = inPort && address == port.Latch;
        if (address >= _ramEnd && !value.IsClean && !data && !latch)
        {
            return false;
        }
        _memory.Set(address, value);
        if (data)
        {
            _memory.Set(port.Latch, value);
        }
        return true;
    }

    private bool IsLatchedDataRegister(uint address)
    {
        return TryFindPort(address, out LatchedPort port) && address == port.Data;
    }

    // The latched port the address belongs to as its data register, latch or
    // key-change latch.
    private bool TryFindPort(uint address, out LatchedPort port)
    {
        foreach (LatchedPort candidate in _ports)
        {
            if (address == candidate.Data || address == candidate.Latch || address == candidate.KeyLatch)
            {
                port = candidate;
                return true;
            }
        }
        port = default;
        return false;
    }

    private bool IsChanged(uint address)
    {
        foreach ((uint word, _) in _changed)
        {
            if (word == address)
            {
                return true;
            }
        }
        return false;
    }

    private ushort ToggleMask(uint address)
    {
        foreach ((uint word, ushort mask) in _changed)
        {
            if (word == address)
            {
                return mask;
            }
        }
        return 0xffff;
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
    /// changed word's starting value, or clean. Registers that change only at
    /// edges read the same in every iteration; a latched data register varies
    /// at most where its latch does.
    /// </summary>
    private Flow Read(uint address)
    {
        if (TryFindPort(address, out LatchedPort port) && address != port.Latch)
        {
            Flow latch = Read(port.Latch);
            return latch.IsClean ? Flow.Clean : Flow.VariesIn(latch.Mask);
        }
        if (_memory.TryGetValue(address, out Flow flow))
        {
            return flow;
        }
        return IsChanged(address) ? Flow.StartOf(address) : Flow.Clean;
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
        if (left.Counts && right.IsClean)
        {
            return Flow.CounterOf(left.Word - 1);
        }
        return right.Counts && left.IsClean ? Flow.CounterOf(right.Word - 1) : Flow.Varies;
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
        return left.Counts && right.IsClean ? Flow.CounterOf(left.Word - 1) : Flow.Varies;
    }

    /// <summary>
    /// A toggle stays one after an exclusive-or with a clean value; otherwise
    /// the varying bits combine. On a word's starting value, which may still
    /// turn out a counter, the toggle's narrow mask is an assumption that
    /// <see cref="Finished"/> confirms.
    /// </summary>
    private Flow Xor(Flow left, Flow right)
    {
        if (left.IsClean && right.IsClean)
        {
            return Flow.Clean;
        }
        if (right.IsClean || left.IsClean)
        {
            Flow other = right.IsClean ? left : right;
            if (other.Toggles)
            {
                // Narrowing to the toggled bits assumes the word toggles; Finished checks it.
                uint word = other.Word - 1;
                if (!_assumedToggles.Contains(word))
                {
                    _assumedToggles.Add(word);
                }
                return Flow.ToggleOf(word, ToggleMask(word));
            }
            return Flow.VariesIn(other.Mask);
        }
        return Flow.VariesIn((ushort)(left.Mask | right.Mask));
    }

    /// <summary>AND with a constant clears the varying bits it clears; with another value they combine.</summary>
    private static Flow And(Flow left, Flow right, int constant)
    {
        ushort mask = constant >= 0 ? (ushort)(left.Mask & constant) : (ushort)(left.Mask | right.Mask);
        return mask == 0 ? Flow.Clean : Flow.VariesIn(mask);
    }

    /// <summary>OR with a constant sets the varying bits it sets; with another value they combine.</summary>
    private static Flow Or(Flow left, Flow right, int constant)
    {
        ushort mask = constant >= 0 ? (ushort)(left.Mask & ~constant) : (ushort)(left.Mask | right.Mask);
        return mask == 0 ? Flow.Clean : Flow.VariesIn(mask);
    }
}
