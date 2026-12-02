// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Table-driven dispatch. Each opcode's shape is decoded once, so the common
/// forms reach their handler through a single switch instead of the nested
/// decode of execute_one and execute_remaining. Handlers reproduce the
/// corresponding generic decoder cases exactly; other opcodes use it.
/// </summary>
public sealed partial class UnspCpu
{
    private static readonly InstructionForm[] InstructionForms = CreateInstructionFormTable();

    private static InstructionForm[] CreateInstructionFormTable()
    {
        var table = new InstructionForm[65536];
        for (int opcode = 0; opcode < table.Length; opcode++)
        {
            table[opcode] = ClassifyInstruction((ushort)opcode);
        }
        return table;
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
            return InstructionForm.Other;
        }
        if (opa == 7 && op1 < 2)
        {
            return InstructionForm.Jump;
        }
        int lowerOp = op1 << 4 | op0;
        if (op0 == 0xe || lowerOp is 0x2d or 0x29)
        {
            return InstructionForm.Other;
        }
        return op1 switch
        {
            0 => InstructionForm.AluBpOffset,
            1 => InstructionForm.AluImmediate6,
            3 when opn == 4 => InstructionForm.AluIndirectDs,
            4 when opn == 0 => InstructionForm.AluRegister,
            4 when opn == 1 => InstructionForm.AluImmediate16,
            4 when opn == 2 => InstructionForm.AluDirect16,
            4 when opn == 3 => InstructionForm.AluStoreDirect16,
            _ => InstructionForm.Other
        };
    }

    private void execute_one(ushort op)
    {
        switch (InstructionForms[op])
        {
            case InstructionForm.Jump:
                execute_jumps(op);
                return;
            case InstructionForm.AluBpOffset:
                ExecuteAluBpOffset(op);
                return;
            case InstructionForm.AluImmediate6:
                ExecuteAlu(op, (ushort)_registers[op >> 9 & 7], (ushort)(op & 0x3f), 0);
                return;
            case InstructionForm.AluRegister:
                ExecuteAlu(op, (ushort)_registers[op >> 9 & 7], (ushort)_registers[op & 7], 0);
                return;
            case InstructionForm.AluImmediate16:
                ExecuteAluImmediate16(op);
                return;
            case InstructionForm.AluDirect16:
                ExecuteAluDirect16(op);
                return;
            case InstructionForm.AluStoreDirect16:
                ExecuteAluStoreDirect16(op);
                return;
            case InstructionForm.AluIndirectDs:
                ExecuteAluIndirectDs(op);
                return;
            default:
                ExecuteGenericInstruction(op);
                return;
        }
    }

    /// <summary>r, [BP + imm6]</summary>
    private void ExecuteAluBpOffset(ushort op)
    {
        uint address = (ushort)(_registers[REG_BP] + (op & 0x3f));
        ushort operand = IsStore(op) ? (ushort)0 : Read16(address);
        ExecuteAlu(op, (ushort)_registers[op >> 9 & 7], operand, address);
    }

    /// <summary>r = rb op imm16</summary>
    private void ExecuteAluImmediate16(ushort op)
    {
        ushort left = (ushort)_registers[op & 7];
        ushort immediate = ReadInstructionWord();
        add_lpc(1);
        ExecuteAlu(op, left, immediate, 0);
    }

    /// <summary>r = rb op [imm16]</summary>
    private void ExecuteAluDirect16(ushort op)
    {
        ushort left = (ushort)_registers[op & 7];
        uint address = ReadInstructionWord();
        add_lpc(1);
        ushort operand = IsStore(op) ? (ushort)0 : Read16(address);
        ExecuteAlu(op, left, operand, address);
    }

    /// <summary>[imm16] = rb op r</summary>
    private void ExecuteAluStoreDirect16(ushort op)
    {
        ushort right = (ushort)_registers[op >> 9 & 7];
        ushort left = (ushort)_registers[op & 7];
        uint address = ReadInstructionWord();
        add_lpc(1);
        uint result = 0;
        if (do_basic_alu_ops((ushort)(op >> 12), ref result, left, right, address, (op >> 9 & 7) != 7))
        {
            Write16(address, result);
        }
    }

    /// <summary>r, [DS:rb]</summary>
    private void ExecuteAluIndirectDs(ushort op)
    {
        uint address = LongRegister(op & 7);
        ushort operand = IsStore(op) ? (ushort)0 : Read16(address);
        ExecuteAlu(op, (ushort)_registers[op >> 9 & 7], operand, address);
    }

    /// <summary>Shared ALU tail: compute, update flags unless the target is PC, write back.</summary>
    private void ExecuteAlu(ushort op, ushort left, ushort right, uint address)
    {
        int target = op >> 9 & 7;
        uint result = 0;
        if (do_basic_alu_ops((ushort)(op >> 12), ref result, left, right, address, target != 7))
        {
            _registers[target] = (ushort)result;
        }
    }

    private static bool IsStore(ushort op)
    {
        return op >> 12 == 0x0d;
    }

    /// <summary>The original nested decoder, for forms without a dedicated handler.</summary>
    private void ExecuteGenericInstruction(ushort op)
    {
        ushort op0 = (ushort)((op >> 12) & 15);
        if (op0 == 0xf)
        {
            execute_fxxx_group(op);
            return;
        }
        if (op0 == 0xe)
        {
            execute_exxx_group(op);
            return;
        }
        execute_remaining(op);
    }
}
