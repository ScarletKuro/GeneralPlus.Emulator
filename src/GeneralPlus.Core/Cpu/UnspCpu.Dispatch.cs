// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.CompilerServices;

namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Table-driven dispatch. Every opcode maps to a handler chosen once by its
/// shape and ALU operation, so executing an instruction is a single indirect
/// call: the nested decode of execute_one/execute_remaining and the ALU
/// operation switch are resolved ahead of time. Handlers reproduce the
/// corresponding generic decoder cases exactly; other opcodes use it.
/// </summary>
public sealed partial class UnspCpu
{
    private static readonly Action<UnspCpu, ushort>[] InstructionHandlers = CreateInstructionHandlers();

    private void execute_one(ushort op)
    {
        InstructionHandlers[op](this, op);
    }

    private static Action<UnspCpu, ushort>[] CreateInstructionHandlers()
    {
        var handlers = new Action<UnspCpu, ushort>[65536];
        for (int opcode = 0; opcode < handlers.Length; opcode++)
        {
            handlers[opcode] = SelectHandler((ushort)opcode);
        }
        return handlers;
    }

    private static Action<UnspCpu, ushort> SelectHandler(ushort opcode)
    {
        InstructionForm form = ClassifyInstruction(opcode);
        return form switch
        {
            InstructionForm.Other => static (cpu, op) => cpu.execute_remaining(op),
            InstructionForm.Jump => static (cpu, op) => cpu.execute_jumps(op),
            InstructionForm.BitGroup => static (cpu, op) => cpu.execute_exxx_group(op),
            InstructionForm.ControlGroup => SelectControlHandler(opcode),
            InstructionForm.Push => static (cpu, op) => cpu.ExecutePush(op),
            InstructionForm.PopOrReturn => static (cpu, op) => cpu.ExecutePopOrReturn(op),
            _ => (opcode >> 12) switch
            {
                0x0 => SelectAluHandler<AddOperation>(form),
                0x1 => SelectAluHandler<AddWithCarryOperation>(form),
                0x2 => SelectAluHandler<SubtractOperation>(form),
                0x3 => SelectAluHandler<SubtractWithCarryOperation>(form),
                0x4 => SelectAluHandler<CompareOperation>(form),
                0x6 => SelectAluHandler<NegateOperation>(form),
                0x8 => SelectAluHandler<XorOperation>(form),
                0x9 => SelectAluHandler<LoadOperation>(form),
                0xa => SelectAluHandler<OrOperation>(form),
                0xb => SelectAluHandler<AndOperation>(form),
                0xc => SelectAluHandler<TestOperation>(form),
                0xd => SelectAluHandler<StoreOperation>(form),
                _ => SelectAluHandler<UndefinedOperation>(form)
            }
        };
    }

    private static Action<UnspCpu, ushort> SelectAluHandler<TOperation>(InstructionForm form)
        where TOperation : struct, IAluOperation
    {
        return form switch
        {
            InstructionForm.AluBpOffset => static (cpu, op) => cpu.ExecuteAluBpOffset<TOperation>(op),
            InstructionForm.AluImmediate6 => static (cpu, op) =>
                cpu.ExecuteAlu<TOperation>(op, (ushort)cpu._registers[op >> 9 & 7], (ushort)(op & 0x3f), 0),
            InstructionForm.AluRegister => static (cpu, op) =>
                cpu.ExecuteAlu<TOperation>(op, (ushort)cpu._registers[op >> 9 & 7], (ushort)cpu._registers[op & 7], 0),
            InstructionForm.AluImmediate16 => static (cpu, op) => cpu.ExecuteAluImmediate16<TOperation>(op),
            InstructionForm.AluDirect16 => static (cpu, op) => cpu.ExecuteAluDirect16<TOperation>(op),
            InstructionForm.AluStoreDirect16 => static (cpu, op) => cpu.ExecuteAluStoreDirect16<TOperation>(op),
            InstructionForm.AluIndirect => static (cpu, op) => cpu.ExecuteAluIndirect<TOperation>(op),
            InstructionForm.AluDirect6 => static (cpu, op) => cpu.ExecuteAluDirect6<TOperation>(op),
            _ => throw new ArgumentOutOfRangeException(nameof(form))
        };
    }

    /// <summary>Follows the decode order of execute_one and execute_remaining.</summary>
    private static InstructionForm ClassifyInstruction(ushort op)
    {
        int op0 = op >> 12;
        int opa = op >> 9 & 7;
        int op1 = op >> 6 & 7;
        int opn = op >> 3 & 7;
        if (op0 == 0xf)
        {
            return InstructionForm.ControlGroup;
        }
        if (opa == 7 && op1 < 2)
        {
            return InstructionForm.Jump;
        }
        if (op0 == 0xe)
        {
            return InstructionForm.BitGroup;
        }
        int lowerOp = op1 << 4 | op0;
        if (lowerOp == 0x2d)
        {
            return InstructionForm.Push;
        }
        if (lowerOp == 0x29)
        {
            return InstructionForm.PopOrReturn;
        }
        InstructionForm form = op1 switch
        {
            0 => InstructionForm.AluBpOffset,
            1 => InstructionForm.AluImmediate6,
            3 => InstructionForm.AluIndirect,
            4 when opn == 0 => InstructionForm.AluRegister,
            4 when opn == 1 => InstructionForm.AluImmediate16,
            4 when opn == 2 => InstructionForm.AluDirect16,
            4 when opn == 3 => InstructionForm.AluStoreDirect16,
            7 => InstructionForm.AluDirect6,
            _ => InstructionForm.Other
        };
        // The specialized ALU handlers work on the program counter field; forms
        // that use SR or PC as an operand, target or pointer take the generic,
        // register-based decoder.
        bool usesRegisterB = form is InstructionForm.AluRegister or InstructionForm.AluImmediate16
            or InstructionForm.AluDirect16 or InstructionForm.AluStoreDirect16 or InstructionForm.AluIndirect;
        if (opa >= REG_SR || usesRegisterB && (op & 7) >= REG_SR)
        {
            return InstructionForm.Other;
        }
        return form;
    }

    // Opcodes that run on current PC and SR registers (see UnspCpu.ProgramCounter.cs).
    private static readonly bool[] RegisterModeOpcodes = CreateRegisterModeTable();

    private static bool[] CreateRegisterModeTable()
    {
        var table = new bool[65536];
        for (int opcode = 0; opcode < table.Length; opcode++)
        {
            table[opcode] = UsesProgramCounterRegisters((ushort)opcode);
        }
        return table;
    }

    /// <summary>
    /// Whether an opcode may read or write PC or SR as data, or move control
    /// flow or the stack through registers. Only jumps, the specialized ALU
    /// forms and group-0 control operations on R0-R5 provably do neither.
    /// </summary>
    private static bool UsesProgramCounterRegisters(ushort op)
    {
        InstructionForm form = ClassifyInstruction(op);
        if (form is InstructionForm.Other or InstructionForm.Push or InstructionForm.PopOrReturn
            or InstructionForm.BitGroup)
        {
            return true;
        }
        if (form != InstructionForm.ControlGroup)
        {
            return false;
        }
        // Group 0 (DS/FR moves, multiply) touches only the registers its fields
        // name; ds = imm6 names none. The other control groups call, return,
        // jump or use extended forms.
        if (((op >> 6) & 7) != 0)
        {
            return true;
        }
        return (op & 0xffc0) != 0xfe00 && ((op >> 9 & 7) >= REG_SR || (op & 7) >= REG_SR);
    }

    /// <summary>r, [BP + imm6]</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ExecuteAluBpOffset<TOperation>(ushort op) where TOperation : struct, IAluOperation
    {
        uint address = (ushort)(_registers[REG_BP] + (op & 0x3f));
        ushort operand = TOperation.Code == 0xd ? (ushort)0 : Read16(address);
        ExecuteAlu<TOperation>(op, (ushort)_registers[op >> 9 & 7], operand, address);
    }

    /// <summary>r = rb op imm16</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ExecuteAluImmediate16<TOperation>(ushort op) where TOperation : struct, IAluOperation
    {
        ushort left = (ushort)_registers[op & 7];
        ushort immediate = FetchImmediate();
        ExecuteAlu<TOperation>(op, left, immediate, 0);
    }

    /// <summary>r = rb op [imm16]</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ExecuteAluDirect16<TOperation>(ushort op) where TOperation : struct, IAluOperation
    {
        ushort left = (ushort)_registers[op & 7];
        uint address = FetchImmediate();
        ushort operand = TOperation.Code == 0xd ? (ushort)0 : Read16(address);
        ExecuteAlu<TOperation>(op, left, operand, address);
    }

    /// <summary>[imm16] = rb op r</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ExecuteAluStoreDirect16<TOperation>(ushort op) where TOperation : struct, IAluOperation
    {
        ushort right = (ushort)_registers[op >> 9 & 7];
        ushort left = (ushort)_registers[op & 7];
        uint address = FetchImmediate();
        uint result = 0;
        if (do_basic_alu_ops(TOperation.Code, ref result, left, right, address, (op >> 9 & 7) != 7))
        {
            Write16(address, result);
        }
    }

    /// <summary>r, [r] and [DS:r] with optional pointer update</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ExecuteAluIndirect<TOperation>(ushort op) where TOperation : struct, IAluOperation
    {
        // Read the target before the pointer update, which may change it.
        ushort left = (ushort)_registers[op >> 9 & 7];
        ushort operand = ReadIndirectOperand(op, out uint address);
        ExecuteAlu<TOperation>(op, left, operand, address);
    }

    /// <summary>r, [imm6]</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ExecuteAluDirect6<TOperation>(ushort op) where TOperation : struct, IAluOperation
    {
        uint address = (uint)(op & 0x3f);
        ushort operand = TOperation.Code == 0xd ? (ushort)0 : Read16(address);
        ExecuteAlu<TOperation>(op, (ushort)_registers[op >> 9 & 7], operand, address);
    }

    /// <summary>Shared ALU tail: compute, update flags unless the target is PC, write back.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ExecuteAlu<TOperation>(ushort op, ushort left, ushort right, uint address)
        where TOperation : struct, IAluOperation
    {
        int target = op >> 9 & 7;
        uint result = 0;
        if (do_basic_alu_ops(TOperation.Code, ref result, left, right, address, target != 7))
        {
            _registers[target] = (ushort)result;
        }
    }

    /// <summary>Opcode group 0xfxxx dispatches on bits 8-6 to its sub-group handlers.</summary>
    private static Action<UnspCpu, ushort> SelectControlHandler(ushort opcode)
    {
        return ((opcode >> 6) & 7) switch
        {
            0 => static (cpu, op) => cpu.execute_fxxx_000_group(op),
            1 => static (cpu, op) => cpu.execute_fxxx_001_group(op),
            2 => static (cpu, op) => cpu.execute_fxxx_010_group(op),
            3 => static (cpu, op) => cpu.execute_fxxx_011_group(op),
            4 => static (cpu, op) => cpu.execute_fxxx_100_group(op),
            5 => static (cpu, op) => cpu.execute_fxxx_101_group(op),
            6 => static (cpu, op) => cpu.execute_fxxx_110_group(op),
            _ => static (cpu, op) => cpu.execute_fxxx_111_group(op)
        };
    }
}
