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
}
