// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Cpu.Compilation;
using static GeneralPlus.Core.Cpu.Compilation.UnspArchitecture;
using static GeneralPlus.Core.Cpu.UnspCpu;

namespace GeneralPlus.Compilation;

/// <summary>
/// Translates a decoded block into one generated function with the block
/// executor's semantics (docs/RECOMPILER.md), written through a
/// backend's <see cref="CodeEmitter"/>.
/// </summary>
/// <remarks>
/// <para>
/// The function takes the address of the context block (<see cref="CompiledContext"/>)
/// and starts at the instruction index stored there, so C# can resume it
/// after handling an exit. It returns <see cref="CompiledExit"/>.
/// </para>
/// <para>
/// Guest registers live in locals, loaded on entry and stored
/// once at the end. An instruction whose memory access is not direct RAM,
/// boot ROM or flash exits before it changes anything, so C# runs exactly
/// that instruction with the executor's semantics. Cycles are added after
/// each instruction, as the executor does, so machine time is exact at
/// every exit.
/// </para>
/// </remarks>
public sealed partial class BlockTranslator
{
    private const int SrLocal = SrIndex;
    private readonly BlockInstruction[] _instructions;
    private readonly uint[] _addresses;
    private readonly CodeEmitter _code;
    private readonly int _context;
    private readonly int[] _registerLocals = new int[16];
    private readonly int _pending;
    private readonly int _exit;
    private readonly int _exitIndex;
    private readonly int _nextPc;
    private readonly int _lastCycles;
    private readonly int _ram;
    private readonly int _flash;
    private readonly int _flashMask;
    private readonly int _left;
    private readonly int _right;
    private readonly int _result;
    private readonly int _address;
    private readonly int _temporary;
    private readonly int _start;
    private readonly int _looped;
    private readonly int _stall0;
    private readonly int _stall1;
    private readonly int _queue;
    private readonly int _queueCount;
    private readonly int _entryPrevious;
    private readonly int _chainPrevious;
    private readonly int _chainOlder;
    private readonly int _taken;
    private readonly int _entry;
    private readonly int _limit;
    private readonly int _done;
    private readonly int _shiftBuffer;
    private readonly int _queueEntry;
    private readonly CpuBus _bus;
    // Where the chip places directly accessed memory: emitted as constants.
    private readonly UnspMemoryLayout _layout;
    // Registers the block stores at fixed addresses: their reads are not cached.
    private readonly HashSet<uint> _storedRegisters;
    private readonly List<uint> _cached = [];
    private readonly ushort _usedRegisters;
    // Depth of the exit block from the current instruction; the loop back
    // to the block's start is always just inside it.
    private int _depth;

    private BlockTranslator(BlockInstruction[] instructions, uint[] addresses, CpuBus bus, UnspMemoryLayout layout, CodeEmitter code)
    {
        _bus = bus;
        _layout = layout;
        _storedRegisters = StoredRegisters(instructions, layout);
        _instructions = instructions;
        _addresses = addresses;
        _code = code;
        _context = CodeEmitter.Context;
        _usedRegisters = UsedRegisters(instructions);
        for (int register = 0; register < 16; register++)
        {
            _registerLocals[register] = (_usedRegisters & (1 << register)) != 0 ? code.AddLocal(CodeType.I32) : -1;
        }
        _pending = code.AddLocal(CodeType.I64);
        _exit = code.AddLocal(CodeType.I32);
        _exitIndex = code.AddLocal(CodeType.I32);
        _nextPc = code.AddLocal(CodeType.I32);
        _lastCycles = code.AddLocal(CodeType.I32);
        _ram = code.AddLocal(CodeType.Address);
        _flash = code.AddLocal(CodeType.Address);
        _flashMask = code.AddLocal(CodeType.I32);
        _left = code.AddLocal(CodeType.I32);
        _right = code.AddLocal(CodeType.I32);
        _result = code.AddLocal(CodeType.I32);
        _address = code.AddLocal(CodeType.I32);
        _temporary = code.AddLocal(CodeType.I32);
        _start = code.AddLocal(CodeType.I32);
        _looped = code.AddLocal(CodeType.I32);
        _stall0 = code.AddLocal(CodeType.I32);
        _stall1 = code.AddLocal(CodeType.I32);
        _queue = code.AddLocal(CodeType.Address);
        _queueCount = code.AddLocal(CodeType.I32);
        _entryPrevious = code.AddLocal(CodeType.I32);
        _chainPrevious = code.AddLocal(CodeType.I32);
        _chainOlder = code.AddLocal(CodeType.I32);
        _taken = code.AddLocal(CodeType.I32);
        _entry = code.AddLocal(CodeType.Address);
        _limit = code.AddLocal(CodeType.I32);
        _done = code.AddLocal(CodeType.I64);
        _shiftBuffer = code.AddLocal(CodeType.Address);
        _queueEntry = code.AddLocal(CodeType.Address);
    }

    // Translated instructions a block must start with to be worth compiling.
    private const int MinimumPrefix = 3;

    /// <summary>
    /// Whether the block starts with enough translatable instructions. Blocks
    /// continue past their loops' jumps, so an untranslated instruction late
    /// in a block is often never reached; it becomes an exit to C#.
    /// </summary>
    public static bool CanTranslate(ReadOnlySpan<BlockInstruction> instructions)
    {
        int prefix = 0;
        while (prefix < instructions.Length && CanTranslate(in instructions[prefix]))
        {
            prefix++;
        }
        return prefix > 0 && prefix >= Math.Min(MinimumPrefix, instructions.Length);
    }

    /// <summary>
    /// Writes a function running the block into <paramref name="code"/>;
    /// <paramref name="addresses"/> holds each instruction's address, then the
    /// fall-through address. Returns the stable registers whose values C#
    /// supplies per call, by cache slot.
    /// </summary>
    public static uint[] Translate(BlockInstruction[] instructions, uint[] addresses, CpuBus bus, UnspMemoryLayout layout,
        CodeEmitter code)
    {
        var translator = new BlockTranslator(instructions, addresses, bus, layout, code);
        translator.Emit();
        return [.. translator._cached];
    }

    private static HashSet<uint> StoredRegisters(BlockInstruction[] instructions, UnspMemoryLayout layout)
    {
        var stored = new HashSet<uint>();
        foreach (ref readonly BlockInstruction instruction in instructions.AsSpan())
        {
            ushort operation = (ushort)(instruction.Opcode >> 12);
            bool store = instruction.Kind == BlockInstructionKind.AluStoreDirect16
                || (instruction.Kind == BlockInstructionKind.AluDirect16 && operation == 0xd);
            if (store && instruction.Operand >= layout.RamEnd)
            {
                stored.Add(instruction.Operand);
            }
        }
        return stored;
    }

    private static bool CanTranslate(in BlockInstruction instruction)
    {
        ushort op = instruction.Opcode;
        return instruction.Kind switch
        {
            BlockInstructionKind.AluBpOffset or BlockInstructionKind.AluImmediate6 or BlockInstructionKind.AluRegister
                or BlockInstructionKind.AluImmediate16 or BlockInstructionKind.AluDirect16
                or BlockInstructionKind.AluStoreDirect16 or BlockInstructionKind.AluIndirect
                or BlockInstructionKind.AluDirect6 or BlockInstructionKind.Jump
                or BlockInstructionKind.ExtendedImmediate6 or BlockInstructionKind.ExtendedRegister
                or BlockInstructionKind.SignedMultiply => true,
            // Data segment moves and the unsigned multiply; FR reads, which
            // depend on the interrupt state, stay interpreted.
            BlockInstructionKind.ControlGroup0 => IsDataSegmentMove(op) || (op & 0xf1f8) != 0xf030,
            BlockInstructionKind.Push or BlockInstructionKind.Call or BlockInstructionKind.Goto => true,
            // The decoder admits only general registers and operations without a store.
            BlockInstructionKind.Shifted => true,
            // The stack addresses are fixed when the stack pointer is not popped into.
            BlockInstructionKind.Pop or BlockInstructionKind.Return => !PopsStackPointer(op),
            // The decoder admits only stack pointers in R0-R5; R8-R15 are moved.
            BlockInstructionKind.ExtendedStack => true,
            BlockInstructionKind.UnsignedMultiply or BlockInstructionKind.ExtendedImmediate16 => true,
            _ => false,
        };
    }

    private static bool PopsStackPointer(ushort op)
    {
        int first = ((op >> 9) & 7) + 1;
        int stack = op & 7;
        return stack >= first && stack < first + ((op >> 3) & 7);
    }

    private static ushort UsedRegisters(BlockInstruction[] instructions)
    {
        // SR always: flags and the data segment.
        int used = 1 << SrIndex;
        foreach (ref readonly BlockInstruction instruction in instructions.AsSpan())
        {
            ushort op = instruction.Opcode;
            int count = (op >> 3) & 7;
            int register = (op >> 9) & 7;
            used |= instruction.Kind switch
            {
                BlockInstructionKind.ExtendedImmediate6 => 1 << (((op >> 9) & 7) + 8),
                BlockInstructionKind.ExtendedRegister => (1 << ExtendedTarget(op)) | (1 << (op & 15)),
                // Multiplies write the product to R4:R3.
                BlockInstructionKind.SignedMultiply => MultiplyRegisters(op),
                BlockInstructionKind.ControlGroup0 when !IsDataSegmentMove(op) => MultiplyRegisters(op),
                // push rA ... rA-count+1, pop rA+1 ... rA+count, through the stack pointer in the low bits
                BlockInstructionKind.Push => (((1 << count) - 1) << (register - count + 1)) | (1 << (op & 7)),
                BlockInstructionKind.Pop or BlockInstructionKind.Return => (((1 << count) - 1) << (register + 1)) | (1 << (op & 7)),
                BlockInstructionKind.ExtendedStack => ExtendedStackRegisters(op),
                BlockInstructionKind.UnsignedMultiply => MultiplyRegisters(op),
                BlockInstructionKind.ExtendedImmediate16 => (1 << ExtendedTarget(op)) | (1 << (op & 15)),
                BlockInstructionKind.Call => 1 << SpIndex,
                BlockInstructionKind.Goto => 0,
                BlockInstructionKind.AluBpOffset => (1 << ((op >> 9) & 7)) | (1 << BpIndex),
                BlockInstructionKind.Jump => 0,
                _ => (1 << ((op >> 9) & 7)) | (1 << (op & 7)),
            };
        }
        // PC (7) is never cached: blocks keep the program counter out of the register file.
        return (ushort)(used & ~(1 << PcIndex));
    }

    private void Emit()
    {
        int count = _instructions.Length;
        LoadAddress(CompiledContext.Ram);
        _code.LocalSet(_ram);
        LoadAddress(CompiledContext.Flash);
        _code.LocalSet(_flash);
        Load(CompiledContext.FlashMask);
        _code.LocalSet(_flashMask);
        _code.LocalGet(_context).I64Load(CompiledContext.Pending).LocalSet(_pending);
        Load(CompiledContext.Start);
        _code.LocalSet(_start);
        Load(CompiledContext.Stall0);
        _code.LocalSet(_stall0);
        Load(CompiledContext.Stall1);
        _code.LocalSet(_stall1);
        Load(CompiledContext.EntryPrevious);
        _code.LocalSet(_entryPrevious);
        LoadAddress(CompiledContext.Queue);
        _code.LocalSet(_queue);
        Load(CompiledContext.QueueCount);
        _code.LocalSet(_queueCount);
        for (int register = 0; register < 16; register++)
        {
            if (_registerLocals[register] >= 0)
            {
                LoadState(register);
                _code.LocalSet(_registerLocals[register]);
            }
        }

        // block $exit { loop $start { block $i(count) { ... block $i0 { br_table } code0 } code1 ... } } epilogue
        _code.Block();
        _code.Loop();
        for (int index = 0; index <= count; index++)
        {
            _code.Block();
        }
        _code.LocalGet(_start);
        EmitBrTable(count);
        _code.Op(StackOp.End);
        for (int index = 0; index < count; index++)
        {
            // Open now: the blocks of the later entries, the loop and the exit block.
            _depth = count - index + 1;
            EmitInstruction(index);
            _code.Op(StackOp.End);
        }
        // Fell through the last instruction.
        _depth = 1;
        SetExit(CompiledExit.Completed, count, _addresses[count]);
        _code.Op(StackOp.End);
        _code.Op(StackOp.End);

        StoreEntryState();
        EmitChain();

        _code.LocalGet(_context).LocalGet(_pending).I64Store(CompiledContext.Pending);
        Store(CompiledContext.ExitIndex, _exitIndex);
        Store(CompiledContext.NextPc, _nextPc);
        Store(CompiledContext.LastCycles, _lastCycles);
        Store(CompiledContext.Looped, _looped);
        Store(CompiledContext.QueueCount, _queueCount);
        for (int register = 0; register < 16; register++)
        {
            if (_registerLocals[register] >= 0)
            {
                _code.LocalGet(_context).AddressLoad(CompiledContext.State).LocalGet(_registerLocals[register]).I32Store((uint)(register * 4));
            }
        }
        _code.LocalGet(_exit);
    }

    private void EmitBrTable(int count)
    {
        // br_table: one target per entry index; out of range completes nothing.
        _code.BrTable(Enumerable.Range(0, count + 1).ToArray(), count);
    }

    private void EmitInstruction(int index)
    {
        ref readonly BlockInstruction instruction = ref _instructions[index];
        ushort op = instruction.Opcode;
        ushort operation = (ushort)(op >> 12);
        if (!CanTranslate(in instruction))
        {
            ExitInterpret(index);
            return;
        }
        switch (instruction.Kind)
        {
            case BlockInstructionKind.AluImmediate6:
                GetRegister((op >> 9) & 7, _left);
                _code.I32Const(op & 0x3f).LocalSet(_right);
                EmitAlu(index, operation, (op >> 9) & 7, constantAddress: 0);
                break;
            case BlockInstructionKind.AluRegister:
                GetRegister((op >> 9) & 7, _left);
                GetRegister(op & 7, _right);
                EmitAlu(index, operation, (op >> 9) & 7, constantAddress: 0);
                break;
            case BlockInstructionKind.AluImmediate16:
                GetRegister(op & 7, _left);
                _code.I32Const(instruction.Operand).LocalSet(_right);
                EmitAlu(index, operation, (op >> 9) & 7, constantAddress: 0);
                break;
            case BlockInstructionKind.AluDirect16:
                EmitDirectAlu(index, operation, op & 7, (op >> 9) & 7, instruction.Operand);
                break;
            case BlockInstructionKind.AluDirect6:
                EmitDirectAlu(index, operation, (op >> 9) & 7, (op >> 9) & 7, (uint)(op & 0x3f));
                break;
            case BlockInstructionKind.AluBpOffset:
                EmitBpOffsetAlu(index, op, operation);
                break;
            case BlockInstructionKind.AluStoreDirect16:
                EmitStoreDirect16(index, op, operation, instruction.Operand);
                break;
            case BlockInstructionKind.AluIndirect:
                EmitIndirectAlu(index, op, operation);
                break;
            case BlockInstructionKind.ExtendedImmediate6:
            {
                int target = ((op >> 9) & 7) + 8;
                GetRegister16(target, _left);
                _code.I32Const(op & 0x3f).LocalSet(_right);
                EmitAlu(index, operation, target, constantAddress: 0);
                break;
            }
            case BlockInstructionKind.ControlGroup0 when IsDataSegmentMove(op):
                EmitDataSegmentMove(op);
                break;
            case BlockInstructionKind.ControlGroup0:
                EmitMultiply(op, signedLeft: false);
                break;
            case BlockInstructionKind.SignedMultiply:
                EmitMultiply(op, signedLeft: true);
                break;
            case BlockInstructionKind.UnsignedMultiply:
                EmitMultiply(op, signedLeft: false, signedRight: false);
                break;
            case BlockInstructionKind.ExtendedImmediate16:
            {
                // Ra = Rb op imm16, on the low 16 bits of Rb as the interpreter
                // reads it: a register can hold more after MULS.
                int target = ExtendedTarget(op);
                GetRegister16(op & 15, _left);
                _code.I32Const(instruction.Operand).LocalSet(_right);
                EmitAlu(index, operation, target, constantAddress: 0);
                break;
            }
            case BlockInstructionKind.ExtendedRegister:
            {
                // The interpreter reads both operands as 16 bits.
                int target = ExtendedTarget(op);
                GetRegister16(target, _left);
                GetRegister16(op & 15, _right);
                EmitAlu(index, operation, target, constantAddress: 0);
                break;
            }
            case BlockInstructionKind.Jump:
                EmitJump(index, op);
                return;
            case BlockInstructionKind.Push:
                EmitPush(index, op);
                break;
            case BlockInstructionKind.Pop:
                EmitPop(index, op);
                break;
            case BlockInstructionKind.ExtendedStack:
                EmitExtendedStack(index, op);
                break;
            case BlockInstructionKind.Call:
                EmitCall(index, op);
                break;
            case BlockInstructionKind.Goto:
                EmitGoto(index, op);
                return;
            case BlockInstructionKind.Return:
                EmitReturn(index, op, instruction.Target);
                return;
            case BlockInstructionKind.Shifted:
                EmitShifted(index, op, operation);
                break;
            default:
                // No translation: C# runs it.
                ExitInterpret(index);
                return;
        }
        AddCycles(index);
    }

    /// <summary>
    /// ALU on _left and _right into the target, with the interpreter's
    /// DoBasicAluOps semantics. Store (13) writes _left to
    /// <paramref name="constantAddress"/>, as the register forms do.
    /// </summary>
    private void EmitAlu(int index, ushort operation, int target, uint constantAddress)
    {
        bool flags = target != PcIndex;
        switch (operation)
        {
            case 0x0:
                Sum(carry: false, subtract: false);
                break;
            case 0x1:
                Sum(carry: true, subtract: false);
                break;
            case 0x2:
            case 0x4:
                Sum(carry: false, subtract: true);
                break;
            case 0x3:
                Sum(carry: true, subtract: true);
                break;
            case 0x6:
                _code.I32Const(0).LocalGet(_right).Op(StackOp.I32Sub).LocalSet(_result);
                break;
            case 0x8:
                Bitwise(StackOp.I32Xor);
                break;
            case 0x9:
                _code.LocalGet(_right).LocalSet(_result);
                break;
            case 0xa:
                Bitwise(StackOp.I32Or);
                break;
            case 0xb:
            case 0xc:
                Bitwise(StackOp.I32And);
                break;
            case 0xd:
                // Store: no flags, no register.
                if (EmitConstantWriteCheck(index, constantAddress, out CompiledRegisterAccess kind))
                {
                    EmitConstantWriteStore(constantAddress, _left, kind);
                }
                return;
            default:
                // Undefined operations change nothing.
                return;
        }
        if (flags)
        {
            if (operation is 0x0 or 0x1 or 0x2 or 0x3 or 0x4)
            {
                UpdateNzsc(subtract: operation is 0x2 or 0x3 or 0x4);
            }
            else
            {
                UpdateNz();
            }
        }
        if (operation is not (0x4 or 0xc))
        {
            _code.LocalGet(_result).I32Const(0xffff).Op(StackOp.I32And);
            SetRegister(target);
        }
    }

    /// <summary>
    /// rA op= rB asr/lsl/lsr/rol/ror n, as ExecuteRemaining: the operand is rB
    /// shifted through the 4-bit shift buffer, which keeps the bits shifted out
    /// (the buffer of the current interrupt level, at
    /// <see cref="CompiledContext.ShiftBuffer"/>). The buffer changes even when
    /// the operation itself does nothing.
    /// </summary>
    private void EmitShifted(int index, ushort op, ushort operation)
    {
        int mode = (op >> 6) & 7;
        int amount = (op >> 3) & 7;
        bool right = (amount & 4) != 0;
        int distance = right ? amount - 3 : amount + 1;
        int target = (op >> 9) & 7;
        GetRegister(target, _left);
        LoadAddress(CompiledContext.ShiftBuffer);
        _code.LocalSet(_shiftBuffer);
        // _right = the buffer.
        _code.LocalGet(_shiftBuffer).I32Load().LocalSet(_right);
        switch (mode)
        {
            case 4:
                // asr: (rB << 4 | buffer) as a sign-extended 20-bit value, shifted right.
                GetRegister(op & 7);
                _code.I32Const(4).Op(StackOp.I32Shl).LocalGet(_right).Op(StackOp.I32Or)
                    .I32Const(12).Op(StackOp.I32Shl).I32Const(12).Op(StackOp.I32ShrS)
                    .I32Const(distance).Op(StackOp.I32ShrS).LocalSet(_temporary);
                StoreShiftBuffer(_temporary, 0);
                SetShiftedOperand(4);
                break;
            case 5 when right:
                // lsr: (rB << 4 | buffer) shifted right.
                GetRegister(op & 7);
                _code.I32Const(4).Op(StackOp.I32Shl).LocalGet(_right).Op(StackOp.I32Or)
                    .I32Const(distance).Op(StackOp.I32ShrU).LocalSet(_temporary);
                StoreShiftBuffer(_temporary, 0);
                SetShiftedOperand(4);
                break;
            case 5:
                // lsl: (buffer << 16 | rB) shifted left.
                _code.LocalGet(_right).I32Const(16).Op(StackOp.I32Shl);
                GetRegister(op & 7);
                _code.Op(StackOp.I32Or).I32Const(distance).Op(StackOp.I32Shl).LocalSet(_temporary);
                StoreShiftBuffer(_temporary, 16);
                SetShiftedOperand(0);
                break;
            default:
                // rol/ror: ((buffer << 16 | rB) << 4 | buffer) shifted.
                _code.LocalGet(_right).I32Const(16).Op(StackOp.I32Shl);
                GetRegister(op & 7);
                _code.Op(StackOp.I32Or).I32Const(4).Op(StackOp.I32Shl).LocalGet(_right).Op(StackOp.I32Or)
                    .I32Const(distance).Op(right ? StackOp.I32ShrU : StackOp.I32Shl).LocalSet(_temporary);
                StoreShiftBuffer(_temporary, right ? 0 : 20);
                SetShiftedOperand(4);
                break;
        }
        EmitAlu(index, operation, target, constantAddress: 0);
    }

    // buffer = (shifted >> position) & 15
    private void StoreShiftBuffer(int shifted, int position)
    {
        _code.LocalGet(_shiftBuffer).LocalGet(shifted).I32Const(position).Op(StackOp.I32ShrU)
            .I32Const(15).Op(StackOp.I32And).I32Store();
    }

    // _right = (_temporary >> position) & 0xffff: the operand.
    private void SetShiftedOperand(int position)
    {
        _code.LocalGet(_temporary).I32Const(position).Op(StackOp.I32ShrU)
            .I32Const(0xffff).Op(StackOp.I32And).LocalSet(_right);
    }

    // _result = _left + (subtract ? ~_right : _right) + (carry ? C : subtract ? 1 : 0)
    private void Sum(bool carry, bool subtract)
    {
        _code.LocalGet(_left).LocalGet(_right);
        if (subtract)
        {
            _code.I32Const(0xffff).Op(StackOp.I32Xor);
        }
        _code.Op(StackOp.I32Add);
        if (carry)
        {
            GetRegister(SrLocal);
            _code.I32Const(CarryShift).Op(StackOp.I32ShrU).I32Const(1).Op(StackOp.I32And).Op(StackOp.I32Add);
        }
        else if (subtract)
        {
            _code.I32Const(1).Op(StackOp.I32Add);
        }
        _code.LocalSet(_result);
    }

    private void Bitwise(StackOp op)
    {
        _code.LocalGet(_left).LocalGet(_right).Op(op).LocalSet(_result);
    }

    private void UpdateNzsc(bool subtract)
    {
        // carry = bit 16; sign = carry ^ bit 15 of (left ^ right'), right' = ~right for subtraction.
        GetRegister(SrLocal);
        _code.I32Const(unchecked((int)~(Negative | Zero | Sign | Carry))).Op(StackOp.I32And);
        NegativeAndZero();
        _code.LocalGet(_result).I32Const(16).Op(StackOp.I32ShrU).I32Const(1).Op(StackOp.I32And).LocalTee(_temporary)
            .I32Const(CarryShift).Op(StackOp.I32Shl).Op(StackOp.I32Or);
        _code.LocalGet(_temporary).LocalGet(_left).LocalGet(_right);
        if (subtract)
        {
            _code.I32Const(0xffff).Op(StackOp.I32Xor);
        }
        _code.Op(StackOp.I32Xor).I32Const(15).Op(StackOp.I32ShrU).I32Const(1).Op(StackOp.I32And).Op(StackOp.I32Xor)
            .I32Const(SignShift).Op(StackOp.I32Shl).Op(StackOp.I32Or);
        SetRegister(SrLocal);
    }

    private void UpdateNz()
    {
        GetRegister(SrLocal);
        _code.I32Const(unchecked((int)~(Negative | Zero))).Op(StackOp.I32And);
        NegativeAndZero();
        SetRegister(SrLocal);
    }

    // Ors N (bit 15 of the result) and Z (low 16 bits zero) into the value on the stack.
    private void NegativeAndZero()
    {
        _code.LocalGet(_result).I32Const(15).Op(StackOp.I32ShrU).I32Const(1).Op(StackOp.I32And)
            .I32Const(NegativeShift).Op(StackOp.I32Shl).Op(StackOp.I32Or);
        _code.LocalGet(_result).I32Const(0xffff).Op(StackOp.I32And).Op(StackOp.I32Eqz)
            .I32Const(ZeroShift).Op(StackOp.I32Shl).Op(StackOp.I32Or);
    }

    /// <summary>r = r op [address] for a fixed address: the access is decided now.</summary>
    private void EmitDirectAlu(int index, ushort operation, int leftRegister, int target, uint address)
    {
        GetRegister(leftRegister, _left);
        if (operation != 0xd)
        {
            EmitConstantRead(index, address, _right);
        }
        EmitAlu(index, operation, target, address);
    }

    private void EmitBpOffsetAlu(int index, ushort op, ushort operation)
    {
        GetRegister(BpIndex);
        _code.I32Const(op & 0x3f).Op(StackOp.I32Add).I32Const(0xffff).Op(StackOp.I32And).LocalSet(_address);
        GetRegister((op >> 9) & 7, _left);
        if (operation == 0xd)
        {
            EmitDirectWrite(index, _left);
            return;
        }
        EmitDirectRead(index, _right);
        EmitAlu(index, operation, (op >> 9) & 7, 0);
    }

    // [A16] = left op right; the result, or for store the left register, is written.
    private void EmitStoreDirect16(int index, ushort op, ushort operation, uint address)
    {
        int rightRegister = (op >> 9) & 7;
        GetRegister(rightRegister, _right);
        GetRegister(op & 7, _left);
        if (operation == 0xd)
        {
            if (EmitConstantWriteCheck(index, address, out CompiledRegisterAccess storeKind))
            {
                EmitConstantWriteStore(address, _left, storeKind);
            }
            return;
        }
        if (operation is 0x4 or 0xc or 0x5 or 0x7 or 0xe or 0xf)
        {
            // Compare and test set flags only; undefined operations do nothing.
            if (operation is 0x4 or 0xc)
            {
                EmitAlu(index, operation, rightRegister == PcIndex ? PcIndex : 0, 0);
            }
            return;
        }
        // The write must be possible before the flags change.
        if (!EmitConstantWriteCheck(index, address, out CompiledRegisterAccess kind))
        {
            return;
        }
        bool flags = rightRegister != PcIndex;
        switch (operation)
        {
            case 0x0:
                Sum(false, false);
                break;
            case 0x1:
                Sum(true, false);
                break;
            case 0x2:
                Sum(false, true);
                break;
            case 0x3:
                Sum(true, true);
                break;
            case 0x6:
                _code.I32Const(0).LocalGet(_right).Op(StackOp.I32Sub).LocalSet(_result);
                break;
            case 0x8:
                Bitwise(StackOp.I32Xor);
                break;
            case 0x9:
                _code.LocalGet(_right).LocalSet(_result);
                break;
            case 0xa:
                Bitwise(StackOp.I32Or);
                break;
            default:
                Bitwise(StackOp.I32And);
                break;
        }
        if (flags)
        {
            if (operation <= 0x3)
            {
                UpdateNzsc(operation is 0x2 or 0x3);
            }
            else
            {
                UpdateNz();
            }
        }
        EmitConstantWriteStore(address, _result, kind);
    }

    /// <summary>
    /// A read of a fixed address: RAM, boot ROM and flash as any direct read;
    /// a stable register from the per-call cache; anything else exits.
    /// </summary>
    private void EmitConstantRead(int index, uint address, int destination)
    {
        if (address < _layout.RamEnd || address - _layout.BootRomStart < _layout.BootRomEnd - _layout.BootRomStart
            || address - _layout.FlashStart < _layout.FlashEnd - _layout.FlashStart)
        {
            _code.I32Const((int)address).LocalSet(_address);
            EmitDirectRead(index, destination);
            return;
        }
        bool stable = (_bus.CompiledAccess(address) & CompiledRegisterAccess.StableRead) != 0;
        int slot = _cached.IndexOf(address);
        if (!stable || _storedRegisters.Contains(address) || (slot < 0 && _cached.Count == CompiledContext.CacheSlots))
        {
            ExitInterpret(index);
            return;
        }
        if (slot < 0)
        {
            slot = _cached.Count;
            _cached.Add(address);
        }
        GateFastPaths(index);
        Load(CompiledContext.Cache + (uint)(slot * 4));
        _code.LocalSet(destination);
    }

    /// <summary>
    /// The exits a write to a fixed address may need, emitted before the
    /// instruction changes anything. False when it always exits.
    /// </summary>
    private bool EmitConstantWriteCheck(int index, uint address, out CompiledRegisterAccess kind)
    {
        kind = CompiledRegisterAccess.PlainStore;
        if (address < _layout.RamEnd)
        {
            return true;
        }
        CompiledRegisterAccess access = _bus.CompiledAccess(address);
        kind = (access & CompiledRegisterAccess.PlainStore) != 0 ? CompiledRegisterAccess.PlainStore
            : (access & CompiledRegisterAccess.QueuedWrite) != 0 ? CompiledRegisterAccess.QueuedWrite
            : CompiledRegisterAccess.None;
        if (kind == CompiledRegisterAccess.None)
        {
            ExitInterpret(index);
            return false;
        }
        GateFastPaths(index);
        if (kind == CompiledRegisterAccess.QueuedWrite)
        {
            // A full queue: C# applies it and runs the instruction itself.
            _code.LocalGet(_queueCount).I32Const(CompiledContext.QueueCapacity).Op(StackOp.I32GeU).If();
            _depth++;
            ExitInterpret(index);
            _code.Op(StackOp.End);
            _depth--;
        }
        return true;
    }

    private void EmitConstantWriteStore(uint address, int source, CompiledRegisterAccess kind)
    {
        if (kind == CompiledRegisterAccess.QueuedWrite)
        {
            // Entry: address, old value, value, captured word; then the word is stored as usual.
            uint capture = _bus.QueuedWriteCapture(address);
            _code.LocalGet(_queue).LocalGet(_queueCount).I32Const(CompiledContext.QueueEntrySize).Op(StackOp.I32Mul).Op(StackOp.I32Add)
                .LocalTee(_queueEntry).I32Const((int)address).I32Store16();
            _code.LocalGet(_queueEntry).LocalGet(_ram).I32Const((int)(address * 2)).Op(StackOp.I32Add).I32Load16U().I32Store16(2);
            _code.LocalGet(_queueEntry).LocalGet(source).I32Store16(4);
            _code.LocalGet(_queueEntry).LocalGet(_ram).I32Const((int)(capture * 2)).Op(StackOp.I32Add).I32Load16U().I32Store16(6);
            _code.LocalGet(_queueCount).I32Const(1).Op(StackOp.I32Add).LocalSet(_queueCount);
        }
        StoreRam(address, () => _code.LocalGet(source));
    }

    // Exits when diagnostics observe the bus, so they see the access.
    private void GateFastPaths(int index)
    {
        Load(CompiledContext.FastPaths);
        _code.Op(StackOp.I32Eqz).If();
        _depth++;
        ExitInterpret(index);
        _code.Op(StackOp.End);
        _depth--;
    }

    private void EmitIndirectAlu(int index, ushort op, ushort operation)
    {
        int target = (op >> 9) & 7;
        int mode = (op >> 3) & 7;
        int pointer = op & 7;
        bool segment = (mode & 4) != 0;
        int update = mode & 3;
        // The target is read before the pointer update, which may change it.
        GetRegister(target, _left);
        // _temporary = the pointer after a pre-increment, without committing it.
        GetRegister(pointer, _temporary);
        if (update == 3)
        {
            _code.LocalGet(_temporary).I32Const(1).Op(StackOp.I32Add).I32Const(0xffff).Op(StackOp.I32And).LocalSet(_temporary);
        }
        // _address = (segment ? DS (after a pre-increment carry) << 16 : 0) | pointer
        _code.LocalGet(_temporary);
        if (segment)
        {
            GetRegister(SrLocal);
            if (update == 3)
            {
                // A pre-increment that wraps carries into DS first.
                _code.LocalGet(_temporary).Op(StackOp.I32Eqz).I32Const(0x400).Op(StackOp.I32Mul).Op(StackOp.I32Add);
            }
            _code.I32Const(6).Op(StackOp.I32Shl).I32Const(0x3f0000).Op(StackOp.I32And).Op(StackOp.I32Or);
        }
        _code.LocalSet(_address);
        if (operation == 0xd)
        {
            EmitWriteCheck(index);
        }
        else
        {
            EmitReadCheck(index);
        }
        // The access is direct: commit the pointer update.
        switch (update)
        {
            case 1:
                GetRegister(pointer);
                _code.I32Const(1).Op(StackOp.I32Sub).I32Const(0xffff).Op(StackOp.I32And);
                SetRegister(pointer);
                if (segment)
                {
                    CarryIntoSegment(pointer, 0xffff, -0x400);
                }
                break;
            case 2:
                GetRegister(pointer);
                _code.I32Const(1).Op(StackOp.I32Add).I32Const(0xffff).Op(StackOp.I32And);
                SetRegister(pointer);
                if (segment)
                {
                    CarryIntoSegment(pointer, 0, 0x400);
                }
                break;
            case 3:
                _code.LocalGet(_temporary);
                SetRegister(pointer);
                if (segment)
                {
                    CarryIntoSegment(pointer, 0, 0x400);
                }
                break;
        }
        if (operation == 0xd)
        {
            WriteChecked(_left);
            return;
        }
        ReadChecked(_right);
        EmitAlu(index, operation, target, 0);
    }

    // SR += delta (32-bit, as the interpreter's uint arithmetic) when the pointer became value.
    // As UnspCpu.StepDataSegment: SR stays 16 bits, DS wraps within its six bits.
    private void CarryIntoSegment(int pointer, int value, int delta)
    {
        GetRegister(SrLocal);
        GetRegister(pointer);
        _code.I32Const(value).Op(StackOp.I32Eq).I32Const(delta).Op(StackOp.I32Mul).Op(StackOp.I32Add)
            .I32Const(0xffff).Op(StackOp.I32And);
        SetRegister(SrLocal);
    }

    private void EmitDataSegmentMove(ushort op)
    {
        if ((op & 0xffc0) == 0xfe00)
        {
            _code.I32Const(op & 0x3f).LocalSet(_temporary);
            SetDataSegment();
        }
        else if ((op & 0xf1f8) == 0xf020)
        {
            // rx = ds
            GetRegister(SrLocal);
            _code.I32Const(10).Op(StackOp.I32ShrU).I32Const(0x3f).Op(StackOp.I32And);
            SetRegister(op & 7);
        }
        else
        {
            // ds = rx
            GetRegister(op & 7, _temporary);
            SetDataSegment();
        }
    }

    private void SetDataSegment()
    {
        GetRegister(SrLocal);
        _code.I32Const(0x03ff).Op(StackOp.I32And);
        _code.LocalGet(_temporary).I32Const(0x3f).Op(StackOp.I32And).I32Const(10).Op(StackOp.I32Shl).Op(StackOp.I32Or);
        SetRegister(SrLocal);
    }

    /// <summary>Exits unless the stack pointer plus each offset, as a 16-bit address, is direct RAM, before anything changes.</summary>
    private void EmitStackCheck(int index, int stack, int first, int last)
    {
        _code.I32Const(0);
        for (int offset = first; offset <= last; offset++)
        {
            GetRegister(stack);
            _code.I32Const(offset).Op(StackOp.I32Add).I32Const(0xffff).Op(StackOp.I32And)
                .I32Const((int)_layout.RamEnd).Op(StackOp.I32GeU).Op(StackOp.I32Or);
        }
        _code.If();
        _depth++;
        ExitInterpret(index);
        _code.Op(StackOp.End);
        _depth--;
    }

    // push rA, rA-1, ...: each register is written at the stack pointer, which then decrements.
    private void EmitPush(int index, ushort op)
    {
        int count = (op >> 3) & 7;
        int register = (op >> 9) & 7;
        int stack = op & 7;
        EmitStackCheck(index, stack, -(count - 1), 0);
        for (int pushed = 0; pushed < count; pushed++)
        {
            StackAddress(stack, 0);
            GetRegister(register - pushed);
            _code.I32Store16();
            StepStack(stack, -1);
        }
    }

    // pop rA+1, rA+2, ...: the stack pointer increments, then the word there is read.
    private void EmitPop(int index, ushort op)
    {
        int count = (op >> 3) & 7;
        int register = (op >> 9) & 7;
        int stack = op & 7;
        EmitStackCheck(index, stack, 1, count);
        for (int popped = 1; popped <= count; popped++)
        {
            StepStack(stack, 1);
            StackAddress(stack, 0);
            _code.I32Load16U();
            SetPoppedRegister(register + popped);
        }
    }

    // Extended push or pop of R8-R15 (UnspCpu.ExecuteExtendedStack): bit 15 selects push,
    // bits 14-12 the count (0 means 8), bits 11-9 the last register pushed or the one
    // before the first popped, bits 3-0 the stack pointer.
    private static int ExtendedStackCount(ushort extension)
    {
        int count = (extension >> 12) & 7;
        return count == 0 ? 8 : count;
    }

    // The register an extended push (item 0, 1, ...) or pop (item 1, 2, ...) moves.
    private static int ExtendedStackRegister(ushort extension, int item)
    {
        int last = (extension >> 9) & 7;
        bool push = (extension & 0x8000) != 0;
        return ((push ? last - item : last + item) & 7) + 8;
    }

    private static int ExtendedStackRegisters(ushort extension)
    {
        int used = 1 << (extension & 15);
        int count = ExtendedStackCount(extension);
        bool push = (extension & 0x8000) != 0;
        for (int item = push ? 0 : 1; item < (push ? count : count + 1); item++)
        {
            used |= 1 << ExtendedStackRegister(extension, item);
        }
        return used;
    }

    private void EmitExtendedStack(int index, ushort extension)
    {
        int count = ExtendedStackCount(extension);
        int stack = extension & 15;
        if ((extension & 0x8000) != 0)
        {
            EmitStackCheck(index, stack, -(count - 1), 0);
            for (int item = 0; item < count; item++)
            {
                StackAddress(stack, 0);
                GetRegister(ExtendedStackRegister(extension, item));
                _code.I32Store16();
                StepStack(stack, -1);
            }
            return;
        }
        EmitStackCheck(index, stack, 1, count);
        for (int item = 1; item <= count; item++)
        {
            StepStack(stack, 1);
            StackAddress(stack, 0);
            _code.I32Load16U();
            SetRegister(ExtendedStackRegister(extension, item));
        }
    }

    // The RAM address of the word at the stack pointer plus offset, as a 16-bit address.
    private void StackAddress(int stack, int offset)
    {
        _code.LocalGet(_ram);
        GetRegister(stack);
        _code.I32Const(offset).Op(StackOp.I32Add).I32Const(0xffff).Op(StackOp.I32And)
            .I32Const(1).Op(StackOp.I32Shl).Op(StackOp.I32Add);
    }

    private void StepStack(int stack, int delta)
    {
        GetRegister(stack);
        _code.I32Const(delta).Op(StackOp.I32Add).I32Const(0xffff).Op(StackOp.I32And);
        SetRegister(stack);
    }

    // The value on the stack goes to a general register, SR, or the PC register in the state.
    private void SetPoppedRegister(int register)
    {
        if (register == PcIndex)
        {
            _code.LocalSet(_temporary);
            StoreProgramCounterRegister(() => _code.LocalGet(_temporary));
            return;
        }
        SetRegister(register);
    }

    private void StoreProgramCounterRegister(Action value)
    {
        _code.LocalGet(_context).AddressLoad(CompiledContext.State);
        value();
        _code.I32Store((uint)(PcIndex * 4));
    }

    // As SetRegisterProgramCounter: the PC register and SR's code-segment bits. The
    // 0xffc0 mask also clears SR bits above 15 that a data-segment carry set.
    private void SetProgramCounterRegisters(uint value)
    {
        StoreProgramCounterRegister(() => _code.I32Const((int)(value & 0xffff)));
        GetRegister(SrLocal);
        _code.I32Const(0xffc0).Op(StackOp.I32And).I32Const((int)((value >> 16) & 63)).Op(StackOp.I32Or);
        SetRegister(SrLocal);
    }

    // call A22: PC and SR, made current past the call, are pushed; then PC and the code segment load the target.
    private void EmitCall(int index, ushort op)
    {
        uint after = (_addresses[index] + 2) & ProgramCounterMask;
        uint target = _addresses[index + 1];
        EmitStackCheck(index, SpIndex, -1, 0);
        SetProgramCounterRegisters(after);
        StackAddress(SpIndex, 0);
        _code.I32Const((int)(after & 0xffff)).I32Store16();
        StepStack(SpIndex, -1);
        StackAddress(SpIndex, 0);
        GetRegister(SrLocal);
        _code.I32Store16();
        StepStack(SpIndex, -1);
        SetProgramCounterRegisters(((uint)(op & 0x3f) << 16) | (target & 0xffff));
    }

    // goto A22: a goto the block followed continues; one ending the block backwards reports a backward branch.
    private void EmitGoto(int index, ushort op)
    {
        uint origin = (_addresses[index] + 1) & ProgramCounterMask;
        uint target = _addresses[index + 1];
        SetProgramCounterRegisters(((uint)(op & 0x3f) << 16) | (target & 0xffff));
        AddCycles(index);
        if (target < origin)
        {
            SetExit(CompiledExit.CompletedBackward, index + 1, target);
        }
    }

    /// <summary>
    /// A return: the popped address is checked against the block's
    /// prediction before anything changes, and a mismatch exits for C#,
    /// which leaves the block as the executor does. A return the block did
    /// not predict ends it at the popped address.
    /// </summary>
    private void EmitReturn(int index, ushort op, uint predicted)
    {
        int count = (op >> 3) & 7;
        int register = (op >> 9) & 7;
        int stack = op & 7;
        uint origin = (_addresses[index] + 1) & ProgramCounterMask;
        EmitStackCheck(index, stack, 1, count);
        // _address = where it returns: the code segment of a popped SR, else the current one, and the popped PC.
        int srOffset = SrIndex - register;
        if (srOffset >= 1)
        {
            StackAddress(stack, srOffset);
            _code.I32Load16U().I32Const(63).Op(StackOp.I32And).I32Const(16).Op(StackOp.I32Shl);
        }
        else
        {
            _code.I32Const((int)(origin & 0x3f0000));
        }
        StackAddress(stack, count);
        _code.I32Load16U().Op(StackOp.I32Or).LocalSet(_address);
        if (predicted != NoTarget)
        {
            _code.LocalGet(_address).I32Const((int)predicted).Op(StackOp.I32Ne).If();
            _depth++;
            ExitInterpret(index);
            _code.Op(StackOp.End);
            _depth--;
        }
        SetProgramCounterRegisters(origin);
        for (int popped = 1; popped <= count; popped++)
        {
            StepStack(stack, 1);
            StackAddress(stack, 0);
            _code.I32Load16U();
            SetPoppedRegister(register + popped);
        }
        AddCycles(index);
        if (predicted == NoTarget)
        {
            SetExitAt(CompiledExit.Completed, index + 1, _address);
        }
    }


    private void EmitJump(int index, ushort op)
    {
        int condition = op >> 12;
        int mask = 0;
        for (int flags = 0; flags < 16; flags++)
        {
            mask |= JumpTaken(condition, flags) ? 1 << flags : 0;
        }
        uint after = (_addresses[index] + 1) & ProgramCounterMask;
        uint displacement = (uint)(op & 0x3f);
        bool backward = (op & 0x40) != 0;
        uint target = (after + (backward ? 0 - displacement : displacement)) & ProgramCounterMask;
        AddCycles(index);
        // if ((mask >> ((sr >> 6) & 15)) & 1) leave the block at the taken branch
        _code.I32Const(mask);
        GetRegister(SrLocal);
        _code.I32Const(CarryShift).Op(StackOp.I32ShrU).I32Const(15).Op(StackOp.I32And).Op(StackOp.I32ShrU)
            .I32Const(1).Op(StackOp.I32And);
        _code.If();
        _depth++;
        if (backward && target == _addresses[0])
        {
            EmitLoopBack(index);
        }
        SetExit(backward ? CompiledExit.BackwardBranch : CompiledExit.ForwardBranch, index, target);
        _code.Op(StackOp.End);
        _depth--;
    }

    /// <summary>
    /// The block's own taken jump back to its start: run the block again
    /// inside the call when the run loop would do nothing in between and
    /// would start the block again (C# sets the bounds per call).
    /// </summary>
    private void EmitLoopBack(int index)
    {
        // AllowLoop && pending + 3 < LoopLimit && looped + index + 1 < InstructionLimit
        Load(CompiledContext.AllowLoop);
        _code.LocalGet(_pending).I64Const(3).Op(StackOp.I64Add)
            .LocalGet(_context).I64Load(CompiledContext.LoopLimit).Op(StackOp.I64LtS).Op(StackOp.I32And);
        _code.LocalGet(_looped).I32Const(index + 1).Op(StackOp.I32Add);
        Load(CompiledContext.InstructionLimit);
        _code.Op(StackOp.I32LtS).Op(StackOp.I32And);
        _code.If();
        _depth++;
        // The taken branch costs three more cycles and empties the pipeline.
        _code.LocalGet(_pending).I64Const(3).Op(StackOp.I64Add).LocalSet(_pending);
        _code.LocalGet(_looped).I32Const(index + 1).Op(StackOp.I32Add).LocalSet(_looped);
        Load(CompiledContext.LoopStall0);
        _code.LocalSet(_stall0);
        Load(CompiledContext.LoopStall1);
        _code.LocalSet(_stall1);
        _code.I32Const(0).LocalSet(_entryPrevious);
        _code.I32Const(0).LocalSet(_start);
        _code.Br(_depth - 1);
        _code.Op(StackOp.End);
        _depth--;
    }

    /// <summary>Exits for C# to run the instruction when <c>_address</c> is not direct RAM, boot ROM or flash.</summary>
    private void EmitReadCheck(int index)
    {
        // if (!(address < RAM end || address in boot ROM || (flash && address in flash window))) exit
        _code.LocalGet(_address).I32Const((int)_layout.RamEnd).Op(StackOp.I32LtU);
        _code.LocalGet(_address).I32Const((int)_layout.BootRomStart).Op(StackOp.I32Sub).I32Const((int)(_layout.BootRomEnd - _layout.BootRomStart)).Op(StackOp.I32LtU)
            .Op(StackOp.I32Or);
        _code.LocalGet(_address).I32Const((int)_layout.FlashStart).Op(StackOp.I32Sub)
            .I32Const((int)(_layout.FlashEnd - _layout.FlashStart)).Op(StackOp.I32LtU)
            .LocalGet(_flash).I32Const(0).Op(StackOp.I32Ne).Op(StackOp.I32And).Op(StackOp.I32Or);
        _code.Op(StackOp.I32Eqz).If();
        _depth++;
        ExitInterpret(index);
        _code.Op(StackOp.End);
        _depth--;
    }

    private void EmitWriteCheck(int index)
    {
        _code.LocalGet(_address).I32Const((int)_layout.RamEnd).Op(StackOp.I32GeU).If();
        _depth++;
        ExitInterpret(index);
        _code.Op(StackOp.End);
        _depth--;
    }

    /// <summary>Reads the checked _address into <paramref name="destination"/>: RAM and boot ROM as words, flash as two bytes.</summary>
    private void ReadChecked(int destination)
    {
        _code.LocalGet(_address).I32Const((int)_layout.FlashStart).Op(StackOp.I32GeU).If();
        _depth++;
        _code.LocalGet(_flash);
        _code.LocalGet(_address).I32Const((int)_layout.FlashStart).Op(StackOp.I32Sub).I32Const(1).Op(StackOp.I32Shl)
            .LocalGet(_flashMask).Op(StackOp.I32And).Op(StackOp.I32Add).I32Load16U().LocalSet(destination);
        _code.Op(StackOp.Else);
        _code.LocalGet(_ram).LocalGet(_address).I32Const(1).Op(StackOp.I32Shl).Op(StackOp.I32Add).I32Load16U().LocalSet(destination);
        _code.Op(StackOp.End);
        _depth--;
    }

    private void WriteChecked(int source)
    {
        _code.LocalGet(_ram).LocalGet(_address).I32Const(1).Op(StackOp.I32Shl).Op(StackOp.I32Add).LocalGet(source).I32Store16();
    }

    private void EmitDirectRead(int index, int destination)
    {
        EmitReadCheck(index);
        ReadChecked(destination);
    }

    private void EmitDirectWrite(int index, int source)
    {
        EmitWriteCheck(index);
        WriteChecked(source);
    }


    private void StoreRam(uint address, Action value)
    {
        _code.LocalGet(_ram).I32Const((int)(address * 2)).Op(StackOp.I32Add);
        value();
        _code.I32Store16();
    }

    private void AddCycles(int index)
    {
        int cycles = _instructions[index].Cycles;
        _code.LocalGet(_pending).I64Const(cycles);
        if (index < 2)
        {
            _code.LocalGet(index == 0 ? _stall0 : _stall1).Op(StackOp.I64ExtendI32S).Op(StackOp.I64Add);
        }
        _code.Op(StackOp.I64Add).LocalSet(_pending);
        _code.I32Const(cycles);
        if (index < 2)
        {
            _code.LocalGet(index == 0 ? _stall0 : _stall1).Op(StackOp.I32Add);
        }
        _code.LocalSet(_lastCycles);
    }

    private void ExitInterpret(int index)
    {
        SetExit(CompiledExit.Interpret, index, _addresses[index]);
    }

    // Records the exit and leaves through the exit block.
    private void SetExit(CompiledExit exit, int index, uint nextPc)
    {
        SetChainHazards(exit, index);
        _code.I32Const((int)exit).LocalSet(_exit);
        _code.I32Const(index).LocalSet(_exitIndex);
        _code.I32Const((int)nextPc).LocalSet(_nextPc);
        _code.Br(_depth);
    }

    // As SetExit, with the next program counter from a local.
    private void SetExitAt(CompiledExit exit, int index, int nextPc)
    {
        SetChainHazards(exit, index);
        _code.I32Const((int)exit).LocalSet(_exit);
        _code.I32Const(index).LocalSet(_exitIndex);
        _code.LocalGet(nextPc).LocalSet(_nextPc);
        _code.Br(_depth);
    }

    private void GetRegister(int register)
    {
        _code.LocalGet(_registerLocals[register]);
    }

    private void GetRegister(int register, int destination)
    {
        _code.LocalGet(_registerLocals[register]).LocalSet(destination);
    }

    // The low 16 bits of a register, as the interpreter's (ushort) reads take them.
    private void GetRegister16(int register, int destination)
    {
        _code.LocalGet(_registerLocals[register]).I32Const(0xffff).Op(StackOp.I32And).LocalSet(destination);
    }


    private void SetRegister(int register)
    {
        _code.LocalSet(_registerLocals[register]);
    }

    private void LoadState(int register)
    {
        _code.LocalGet(_context).AddressLoad(CompiledContext.State).I32Load((uint)(register * 4));
    }

    private void Load(uint offset)
    {
        _code.LocalGet(_context).I32Load(offset);
    }

    private void LoadAddress(uint offset)
    {
        _code.LocalGet(_context).AddressLoad(offset);
    }

    private void Store(uint offset, int local)
    {
        _code.LocalGet(_context).LocalGet(local).I32Store(offset);
    }
}
