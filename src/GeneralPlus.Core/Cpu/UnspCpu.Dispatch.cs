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
/// <remarks>
/// Handlers receive the program counter after the opcode word and return the
/// next program counter, so it can stay in a register across instructions.
/// Register-mode opcodes (see UnspCpu.ProgramCounter.cs) run their
/// reference-derived code on current PC and SR registers instead.
/// </remarks>
public sealed partial class UnspCpu
{
    private delegate uint InstructionHandler(UnspCpu cpu, ushort opcode, uint pc);

    private static readonly InstructionHandler[] InstructionHandlers = CreateInstructionHandlers();

    private static InstructionHandler[] CreateInstructionHandlers()
    {
        var handlers = new InstructionHandler[65536];
        for (int opcode = 0; opcode < handlers.Length; opcode++)
        {
            handlers[opcode] = SelectHandler((ushort)opcode);
        }
        return handlers;
    }

    private static InstructionHandler SelectHandler(ushort opcode)
    {
        InstructionForm form = ClassifyInstruction(opcode);
        if (UsesProgramCounterRegisters(opcode))
        {
            return SelectRegisterModeHandler(form, opcode);
        }
        return form switch
        {
            InstructionForm.Jump => static (cpu, op, pc) => cpu.ExecuteJump(op, pc),
            // Only group 0 of the control opcodes is free of PC and SR use.
            InstructionForm.ControlGroup => static (cpu, op, pc) =>
            {
                cpu.execute_fxxx_000_group(op);
                return pc;
            },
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

    private static InstructionHandler SelectAluHandler<TOperation>(InstructionForm form)
        where TOperation : struct, IAluOperation
    {
        return form switch
        {
            InstructionForm.AluBpOffset => static (cpu, op, pc) => cpu.ExecuteAluBpOffset<TOperation>(op, pc),
            InstructionForm.AluImmediate6 => static (cpu, op, pc) =>
            {
                cpu.ExecuteAlu<TOperation>(op, (ushort)cpu._registers[op >> 9 & 7], (ushort)(op & 0x3f), 0);
                return pc;
            },
            InstructionForm.AluRegister => static (cpu, op, pc) =>
            {
                cpu.ExecuteAlu<TOperation>(op, (ushort)cpu._registers[op >> 9 & 7], (ushort)cpu._registers[op & 7], 0);
                return pc;
            },
            InstructionForm.AluImmediate16 => static (cpu, op, pc) => cpu.ExecuteAluImmediate16<TOperation>(op, pc),
            InstructionForm.AluDirect16 => static (cpu, op, pc) => cpu.ExecuteAluDirect16<TOperation>(op, pc),
            InstructionForm.AluStoreDirect16 => static (cpu, op, pc) => cpu.ExecuteAluStoreDirect16<TOperation>(op, pc),
            InstructionForm.AluIndirect => static (cpu, op, pc) => cpu.ExecuteAluIndirect<TOperation>(op, pc),
            InstructionForm.AluDirect6 => static (cpu, op, pc) => cpu.ExecuteAluDirect6<TOperation>(op, pc),
            _ => throw new ArgumentOutOfRangeException(nameof(form))
        };
    }

    /// <summary>Register-mode opcodes run on current PC and SR registers.</summary>
    private static InstructionHandler SelectRegisterModeHandler(InstructionForm form, ushort opcode)
    {
        return form switch
        {
            InstructionForm.BitGroup => static (cpu, op, pc) =>
            {
                cpu.SetRegisterProgramCounter(pc);
                cpu.execute_exxx_group(op);
                return cpu.RegisterProgramCounter;
            },
            InstructionForm.Push => static (cpu, op, pc) =>
            {
                cpu.SetRegisterProgramCounter(pc);
                cpu.ExecutePush(op);
                return cpu.RegisterProgramCounter;
            },
            InstructionForm.PopOrReturn => static (cpu, op, pc) =>
            {
                cpu.SetRegisterProgramCounter(pc);
                cpu.ExecutePopOrReturn(op);
                return cpu.RegisterProgramCounter;
            },
            InstructionForm.ControlGroup => SelectControlHandler(opcode),
            _ => static (cpu, op, pc) =>
            {
                cpu.SetRegisterProgramCounter(pc);
                cpu.execute_remaining(op);
                return cpu.RegisterProgramCounter;
            }
        };
    }

    /// <summary>Opcode group 0xfxxx dispatches on bits 8-6 to its sub-group handlers.</summary>
    private static InstructionHandler SelectControlHandler(ushort opcode)
    {
        return ((opcode >> 6) & 7) switch
        {
            0 => static (cpu, op, pc) =>
            {
                cpu.SetRegisterProgramCounter(pc);
                cpu.execute_fxxx_000_group(op);
                return cpu.RegisterProgramCounter;
            },
            1 => static (cpu, op, pc) =>
            {
                cpu.SetRegisterProgramCounter(pc);
                cpu.execute_fxxx_001_group(op);
                return cpu.RegisterProgramCounter;
            },
            2 => static (cpu, op, pc) =>
            {
                cpu.SetRegisterProgramCounter(pc);
                cpu.execute_fxxx_010_group(op);
                return cpu.RegisterProgramCounter;
            },
            3 => static (cpu, op, pc) =>
            {
                cpu.SetRegisterProgramCounter(pc);
                cpu.execute_fxxx_011_group(op);
                return cpu.RegisterProgramCounter;
            },
            4 => static (cpu, op, pc) =>
            {
                cpu.SetRegisterProgramCounter(pc);
                cpu.execute_fxxx_100_group(op);
                return cpu.RegisterProgramCounter;
            },
            5 => static (cpu, op, pc) =>
            {
                cpu.SetRegisterProgramCounter(pc);
                cpu.execute_fxxx_101_group(op);
                return cpu.RegisterProgramCounter;
            },
            6 => static (cpu, op, pc) =>
            {
                cpu.SetRegisterProgramCounter(pc);
                cpu.execute_fxxx_110_group(op);
                return cpu.RegisterProgramCounter;
            },
            _ => static (cpu, op, pc) =>
            {
                cpu.SetRegisterProgramCounter(pc);
                cpu.execute_fxxx_111_group(op);
                return cpu.RegisterProgramCounter;
            }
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
        // The specialized ALU handlers keep the program counter in a register;
        // forms that use SR or PC as an operand, target or pointer take the
        // generic, register-based decoder.
        bool usesRegisterB = form is InstructionForm.AluRegister or InstructionForm.AluImmediate16
            or InstructionForm.AluDirect16 or InstructionForm.AluStoreDirect16 or InstructionForm.AluIndirect;
        if (opa >= REG_SR || usesRegisterB && (op & 7) >= REG_SR)
        {
            return InstructionForm.Other;
        }
        return form;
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

    /// <summary>Conditional relative jump.</summary>
    private uint ExecuteJump(ushort op, uint pc)
    {
        uint flags = (_registers[REG_SR] >> UNSP_C_SHIFT) & 15;
        if (!JumpConditions[(op >> 12) << 4 | (int)flags])
        {
            return pc;
        }
        uint displacement = (uint)(op & 0x3f);
        bool backward = (op & 0x40) != 0;
        _instructionAccess |= backward ? AccessBranchTaken | AccessBackwardBranch : AccessBranchTaken;
        return (pc + (backward ? 0 - displacement : displacement)) & ProgramCounterMask;
    }

    /// <summary>r, [BP + imm6]</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint ExecuteAluBpOffset<TOperation>(ushort op, uint pc) where TOperation : struct, IAluOperation
    {
        uint address = (ushort)(_registers[REG_BP] + (op & 0x3f));
        ushort operand = TOperation.Code == 0xd ? (ushort)0 : Read16(address);
        ExecuteAlu<TOperation>(op, (ushort)_registers[op >> 9 & 7], operand, address);
        return pc;
    }

    /// <summary>r = rb op imm16</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint ExecuteAluImmediate16<TOperation>(ushort op, uint pc) where TOperation : struct, IAluOperation
    {
        ushort left = (ushort)_registers[op & 7];
        ushort immediate = ReadInstructionWord(pc);
        ExecuteAlu<TOperation>(op, left, immediate, 0);
        return (pc + 1) & ProgramCounterMask;
    }

    /// <summary>r = rb op [imm16]</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint ExecuteAluDirect16<TOperation>(ushort op, uint pc) where TOperation : struct, IAluOperation
    {
        ushort left = (ushort)_registers[op & 7];
        uint address = ReadInstructionWord(pc);
        ushort operand = TOperation.Code == 0xd ? (ushort)0 : Read16(address);
        ExecuteAlu<TOperation>(op, left, operand, address);
        return (pc + 1) & ProgramCounterMask;
    }

    /// <summary>[imm16] = rb op r</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint ExecuteAluStoreDirect16<TOperation>(ushort op, uint pc) where TOperation : struct, IAluOperation
    {
        ushort right = (ushort)_registers[op >> 9 & 7];
        ushort left = (ushort)_registers[op & 7];
        uint address = ReadInstructionWord(pc);
        uint result = 0;
        if (do_basic_alu_ops(TOperation.Code, ref result, left, right, address, (op >> 9 & 7) != 7))
        {
            Write16(address, result);
        }
        return (pc + 1) & ProgramCounterMask;
    }

    /// <summary>r, [r] and [DS:r] with optional pointer update</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint ExecuteAluIndirect<TOperation>(ushort op, uint pc) where TOperation : struct, IAluOperation
    {
        // Read the target before the pointer update, which may change it.
        ushort left = (ushort)_registers[op >> 9 & 7];
        ushort operand = ReadIndirectOperand(op, out uint address);
        ExecuteAlu<TOperation>(op, left, operand, address);
        return pc;
    }

    /// <summary>r, [imm6]</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint ExecuteAluDirect6<TOperation>(ushort op, uint pc) where TOperation : struct, IAluOperation
    {
        uint address = (uint)(op & 0x3f);
        ushort operand = TOperation.Code == 0xd ? (ushort)0 : Read16(address);
        ExecuteAlu<TOperation>(op, (ushort)_registers[op >> 9 & 7], operand, address);
        return pc;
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
}
