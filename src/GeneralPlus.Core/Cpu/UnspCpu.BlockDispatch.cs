// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.CompilerServices;

namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Block instruction dispatch: one case per instruction form, calling the
/// form's shared body (UnspCpu.Dispatch.cs) with the operation from the
/// opcode or extension word, as the generic per-form handlers do.
/// </summary>
/// <remarks>
/// A switch rather than function pointers: WebAssembly compiles it into a jump
/// table and the bodies are inlined, while its indirect calls are costly
/// (Tetris under WebAssembly: 27.4 to 23.3 ns per instruction). A case per
/// form and operation, with the operation as a constant, makes the executor
/// too large for the desktop compilers (30-40% slower) without helping Tetris
/// under WebAssembly, so the operation stays a value.
/// </remarks>
public sealed partial class UnspCpu
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint ExecuteBlockInstruction(in DecodedInstruction instruction, uint pc)
    {
        ushort op = instruction.Opcode;
        ushort operation = (ushort)(op >> 12);
        switch (instruction.Kind)
        {
            case BlockInstructionKind.AluBpOffset:
                return ExecuteAluBpOffset(op, pc, operation);
            case BlockInstructionKind.AluImmediate6:
                return ExecuteAluImmediate6(op, pc, operation);
            case BlockInstructionKind.AluRegister:
                return ExecuteAluRegister(op, pc, operation);
            case BlockInstructionKind.AluImmediate16:
                ApplyAluImmediate16(op, operation, instruction.Operand);
                return (pc + 1) & ProgramCounterMask;
            case BlockInstructionKind.AluDirect16:
                ApplyAluDirect16(op, operation, instruction.Operand);
                return (pc + 1) & ProgramCounterMask;
            case BlockInstructionKind.AluStoreDirect16:
                ApplyAluStoreDirect16(op, operation, instruction.Operand);
                return (pc + 1) & ProgramCounterMask;
            case BlockInstructionKind.AluIndirect:
                return ExecuteAluIndirect(op, pc, operation);
            case BlockInstructionKind.AluDirect6:
                return ExecuteAluDirect6(op, pc, operation);
            case BlockInstructionKind.Jump:
                pc = ExecuteJump(op, pc);
                // A taken jump leaves the block like an access.
                _busAccess |= (_instructionAccess & AccessBranchTaken) != 0;
                return pc;
            case BlockInstructionKind.ControlGroup0:
                execute_fxxx_000_group(op);
                return pc;
            case BlockInstructionKind.Push:
                ExecutePush(op);
                return pc;
            case BlockInstructionKind.Pop:
                ExecutePop(op);
                return pc;
            case BlockInstructionKind.Shifted:
                execute_remaining(op);
                return pc;
            case BlockInstructionKind.SignedMultiply:
                execute_fxxx_100_group(op);
                return pc;
            case BlockInstructionKind.Call:
                // As the register-based handlers: PC and SR go through the
                // register file.
                SetRegisterProgramCounter(pc);
                execute_fxxx_001_group(op);
                return RegisterProgramCounter;
            case BlockInstructionKind.Return:
                SetRegisterProgramCounter(pc);
                ExecutePop(op);
                return RegisterProgramCounter;
            case BlockInstructionKind.ExtendedRegister:
                return ExecuteExtendedRegister(op, pc, operation);
            default:
                return ExecuteExtendedImmediate6(op, pc, operation);
        }
    }
}
