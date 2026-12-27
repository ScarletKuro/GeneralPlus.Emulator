// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Disassembly;

/// <summary>What each encoding does to the program counter.</summary>
public static partial class UnspDisassembler
{
    private const int ExtendedPrefix = 0xff80;
    private const int InterruptReturn = 0x9a98;
    private const int ProgramCounter = 7;

    /// <summary>Where the CPU goes after an instruction, from its first word and the one after it.</summary>
    public static InstructionFlow FlowOf(ushort opcode, ushort next)
    {
        int group = opcode >> 12;
        if (opcode is 0 or 0xffff)
        {
            return InstructionFlow.Next;
        }
        if (group == 0xf)
        {
            return opcode == ExtendedPrefix ? ExtendedFlow(next) : ControlFlow(opcode);
        }
        int registerA = (opcode >> 9) & 7;
        int mode = (opcode >> 6) & 7;
        int n = (opcode >> 3) & 7;
        if (group == Load && mode == 2)
        {
            // POP loads registers A + 1 through A + N; RETI has an encoding of its own.
            return opcode == InterruptReturn || (n > 0 && registerA + n == ProgramCounter) ? InstructionFlow.Return : InstructionFlow.Next;
        }
        if (registerA != ProgramCounter)
        {
            return InstructionFlow.Next;
        }
        if (mode < 2)
        {
            return group == 0xe ? InstructionFlow.NearJump : InstructionFlow.Branch;
        }
        bool assigns = group == 0xe
            ? (opcode & 0xf188) == 0xe108 // A shift of A by a register.
            : AssignsRegister(group) && mode != 2 && !(mode == 4 && n == 3); // N = 3 writes memory.
        return assigns ? InstructionFlow.CalculatedJump : InstructionFlow.Next;
    }

    private static InstructionFlow ControlFlow(int op)
    {
        return op switch
        {
            _ when (op & 0xf3c0) == 0xf040 => InstructionFlow.Call,
            _ when (op & 0xf1e7) == 0xf161 => InstructionFlow.CalculatedCall,
            _ when (op & 0xffc0) == 0xfe80 => InstructionFlow.FarJump,
            _ when (op & 0xffc0) == 0xfec0 => InstructionFlow.CalculatedJump,
            _ when (op & 0xffc0) == 0xfe00 => InstructionFlow.Next, // DS = a number, which the next form would match.
            _ when (op & 0xf1ef) == 0xf027 => InstructionFlow.CalculatedJump, // PC = DS or FR.
            _ => InstructionFlow.Next
        };
    }

    /// <summary>Extended forms 0, 4 and 6 assign to any register, the others to R8–R15 or memory.</summary>
    private static InstructionFlow ExtendedFlow(int second)
    {
        bool anyRegister = ((second >> 4) & 0xf) is 0 or 4 or 6;
        return anyRegister && (second & 0x0f00) == ProgramCounter << 9 && AssignsRegister(second >> 12)
            ? InstructionFlow.CalculatedJump
            : InstructionFlow.Next;
    }

    /// <summary>Whether an ALU operation puts its result in register A.</summary>
    private static bool AssignsRegister(int operation)
    {
        return operation is not (Compare or Test or Store or 5 or 7 or 14 or 15);
    }
}
