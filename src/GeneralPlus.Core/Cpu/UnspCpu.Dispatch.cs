// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.CompilerServices;

namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Table-driven dispatch. Every opcode maps to a handler chosen once by its
/// form, so executing an instruction is a single indirect call: the nested
/// decode of ExecuteInstruction/ExecuteRemaining (the reference's execute_one and
/// execute_remaining) is resolved ahead of time. ALU
/// handlers pass their operation to a shared body per operand form (see
/// UnspCpu.AluHandlers.cs). Handlers reproduce the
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
    /// <summary>
    /// Handler of each opcode. Handlers are static methods called through
    /// function pointers: a direct indirect call, without a delegate's target
    /// object and invocation thunk.
    /// </summary>
    private static readonly unsafe delegate*<UnspCpu, ushort, uint, uint>[] InstructionHandlers = CreateInstructionHandlers();

    private static unsafe delegate*<UnspCpu, ushort, uint, uint>[] CreateInstructionHandlers()
    {
        var handlers = new delegate*<UnspCpu, ushort, uint, uint>[65536];
        for (int opcode = 0; opcode < handlers.Length; opcode++)
        {
            handlers[opcode] = SelectHandler((ushort)opcode);
        }
        return handlers;
    }

    private const ushort LoadProgramCounterOpcode = 0x9f0f;

    private static unsafe delegate*<UnspCpu, ushort, uint, uint> SelectHandler(ushort opcode)
    {
        if (opcode == 0xff80)
        {
            // The extension word selects the operation; see ExtendedHandlers.
            return &Extended;
        }
        if (opcode == LoadProgramCounterOpcode)
        {
            return &LoadProgramCounter;
        }
        InstructionForm form = ClassifyInstruction(opcode);
        if (UsesProgramCounterRegisters(opcode))
        {
            return SelectRegisterModeHandler(form, opcode);
        }
        return form switch
        {
            InstructionForm.Jump => &Jump,
            // Only group 0 of the control opcodes is free of PC and SR use.
            InstructionForm.ControlGroup => &ControlGroup0,
            // The operation is opcode bits 15-12.
            _ => SelectAluHandler(form, opcode >> 12)
        };
    }

    /// <summary>
    /// Handler of each extended operation, indexed by the extension word that
    /// follows opcode 0xff80. Register and immediate forms on registers other
    /// than SR and PC are specialized; the rest run the generic extended
    /// decoder on current PC and SR registers.
    /// </summary>
    private static readonly unsafe delegate*<UnspCpu, ushort, uint, uint>[] ExtendedHandlers = CreateExtendedHandlers();

    private static unsafe delegate*<UnspCpu, ushort, uint, uint>[] CreateExtendedHandlers()
    {
        var handlers = new delegate*<UnspCpu, ushort, uint, uint>[65536];
        for (int extension = 0; extension < handlers.Length; extension++)
        {
            handlers[extension] = SelectExtendedHandler((ushort)extension);
        }
        return handlers;
    }

    /// <summary>Follows the group decode of ExecuteExtendedOperation.</summary>
    private static unsafe delegate*<UnspCpu, ushort, uint, uint> SelectExtendedHandler(ushort extension)
    {
        if (!IsSpecializedExtension(extension, out bool register))
        {
            return &ExtendedOnRegisters;
        }
        // The operation is extension bits 15-12.
        return SelectExtendedAluHandler(register, extension >> 12);
    }

    /// <summary>
    /// Whether an extension word has a specialized handler: the register form
    /// on registers other than SR and PC, or the IM6 form on R8-R15, with a
    /// defined operation other than store. These access no memory.
    /// </summary>
    private static bool IsSpecializedExtension(ushort extension, out bool register)
    {
        int group = (extension & 0x01f0) >> 4;
        int ra = ((extension >> 9) & 7) | ((extension >> 5) & 8);
        int rb = extension & 15;
        register = group is 0x00 or 0x10
            && ra is not (SrIndex or PcIndex) && rb is not (SrIndex or PcIndex);
        // Rx is R8-R15. Store has no immediate form.
        bool immediate6 = group is >= 0x18 and <= 0x1b;
        return (register || immediate6) && (extension >> 12) is not (0x5 or 0x7 or >= 0xd);
    }

    /// <summary>Register-mode opcodes run on current PC and SR registers.</summary>
    private static unsafe delegate*<UnspCpu, ushort, uint, uint> SelectRegisterModeHandler(InstructionForm form, ushort opcode)
    {
        return form switch
        {
            InstructionForm.BitGroup => &BitGroupOnRegisters,
            InstructionForm.Push => &PushOnRegisters,
            InstructionForm.PopOrReturn => &PopOrReturnOnRegisters,
            // Opcode group 0xfxxx dispatches on bits 8-6 to its sub-group handlers.
            InstructionForm.ControlGroup => ((opcode >> 6) & 7) switch
            {
                0 => &ControlGroup0OnRegisters,
                1 => &ControlGroup1OnRegisters,
                2 => &ControlGroup2OnRegisters,
                3 => &ControlGroup3OnRegisters,
                4 => &ControlGroup4OnRegisters,
                5 => &ControlGroup5OnRegisters,
                6 => &ControlGroup6OnRegisters,
                _ => &ControlGroup7OnRegisters
            },
            _ => &RemainingOnRegisters
        };
    }

    /// <summary>Follows the decode order of ExecuteInstruction and ExecuteRemaining.</summary>
    private static InstructionForm ClassifyInstruction(ushort op)
    {
        int op0 = op >> 12;
        int opa = (op >> 9) & 7;
        int op1 = (op >> 6) & 7;
        int opn = (op >> 3) & 7;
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
        int lowerOp = (op1 << 4) | op0;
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
        if (opa >= SrIndex || (usesRegisterB && (op & 7) >= SrIndex))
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
        return (op & 0xffc0) != 0xfe00 && (((op >> 9) & 7) >= SrIndex || (op & 7) >= SrIndex);
    }

    /// <summary>Conditional relative jump.</summary>
    private uint ExecuteJump(ushort op, uint pc)
    {
        uint flags = (RegisterAt(SrIndex) >> CarryShift) & 15;
        if (!JumpConditions[((op >> 12) << 4) | (int)flags])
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
    private uint ExecuteAluBpOffset(ushort op, uint pc, ushort operation)
    {
        uint address = (ushort)(RegisterAt(BpIndex) + (op & 0x3f));
        ushort operand = operation == 0xd ? (ushort)0 : Read16(address);
        ExecuteAlu(op, operation, (ushort)RegisterAt((op >> 9) & 7), operand, address);
        return pc;
    }

    /// <summary>r = rb op imm16, fetching the immediate.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint ExecuteAluImmediate16(ushort op, uint pc, ushort operation)
    {
        ApplyAluImmediate16(op, operation, ReadInstructionWord(pc));
        return (pc + 1) & ProgramCounterMask;
    }

    /// <summary>r = rb op [imm16], fetching the address.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint ExecuteAluDirect16(ushort op, uint pc, ushort operation)
    {
        ApplyAluDirect16(op, operation, ReadInstructionWord(pc));
        return (pc + 1) & ProgramCounterMask;
    }

    /// <summary>[imm16] = rb op r, fetching the address.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint ExecuteAluStoreDirect16(ushort op, uint pc, ushort operation)
    {
        ApplyAluStoreDirect16(op, operation, ReadInstructionWord(pc));
        return (pc + 1) & ProgramCounterMask;
    }

    /// <summary>r = rb op imm16, given the instruction's second word; blocks pass it from decoding.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ApplyAluImmediate16(ushort op, ushort operation, ushort immediate)
    {
        ushort left = (ushort)RegisterAt(op & 7);
        ExecuteAlu(op, operation, left, immediate, 0);
    }

    /// <summary>r = rb op [imm16], given the instruction's second word.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ApplyAluDirect16(ushort op, ushort operation, uint address)
    {
        ushort left = (ushort)RegisterAt(op & 7);
        ushort operand = operation == 0xd ? (ushort)0 : Read16(address);
        ExecuteAlu(op, operation, left, operand, address);
    }

    /// <summary>[imm16] = rb op r, given the instruction's second word.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ApplyAluStoreDirect16(ushort op, ushort operation, uint address)
    {
        ushort right = (ushort)RegisterAt((op >> 9) & 7);
        ushort left = (ushort)RegisterAt(op & 7);
        uint result = 0;
        if (DoBasicAluOps(operation, ref result, left, right, address, ((op >> 9) & 7) != 7))
        {
            Write16(address, result);
        }
    }

    /// <summary>r, [r] and [DS:r] with optional pointer update</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint ExecuteAluIndirect(ushort op, uint pc, ushort operation)
    {
        // Read the target before the pointer update, which may change it.
        ushort left = (ushort)RegisterAt((op >> 9) & 7);
        ushort operand = ReadIndirectOperand(op, out uint address);
        ExecuteAlu(op, operation, left, operand, address);
        return pc;
    }

    /// <summary>r, [imm6]</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint ExecuteAluDirect6(ushort op, uint pc, ushort operation)
    {
        uint address = (uint)(op & 0x3f);
        ushort operand = operation == 0xd ? (ushort)0 : Read16(address);
        ExecuteAlu(op, operation, (ushort)RegisterAt((op >> 9) & 7), operand, address);
        return pc;
    }

    /// <summary>Shared ALU tail: compute, update flags unless the target is PC, write back.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ExecuteAlu(ushort op, ushort operation, ushort left, ushort right, uint address)
    {
        int target = (op >> 9) & 7;
        uint result = 0;
        if (DoBasicAluOps(operation, ref result, left, right, address, target != 7))
        {
            RegisterAt(target) = (ushort)result;
        }
    }

    /// <summary>r op= imm6</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint ExecuteAluImmediate6(ushort op, uint pc, ushort operation)
    {
        ExecuteAlu(op, operation, (ushort)RegisterAt((op >> 9) & 7), (ushort)(op & 0x3f), 0);
        return pc;
    }

    /// <summary>r op= rs</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint ExecuteAluRegister(ushort op, uint pc, ushort operation)
    {
        ExecuteAlu(op, operation, (ushort)RegisterAt((op >> 9) & 7), (ushort)RegisterAt(op & 7), 0);
        return pc;
    }

    /// <summary>Extended Ra op= Rb over R0-R15, neither of them SR or PC</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint ExecuteExtendedRegister(ushort extension, uint pc, ushort operation)
    {
        int ra = ((extension >> 9) & 7) | ((extension >> 5) & 8);
        ushort left = (ushort)RegisterAt(ra);
        uint result = 0;
        if (DoBasicAluOps(operation, ref result, left, (ushort)RegisterAt(extension & 15), left, true))
        {
            RegisterAt(ra) = (ushort)result;
        }
        return pc;
    }

    /// <summary>Extended Rx op= imm6 for Rx in R8-R15</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint ExecuteExtendedImmediate6(ushort extension, uint pc, ushort operation)
    {
        int rx = ((extension >> 9) & 7) + 8;
        uint result = 0;
        if (DoBasicAluOps(operation, ref result, (ushort)RegisterAt(rx), (ushort)(extension & 0x3f), 0, true))
        {
            RegisterAt(rx) = (ushort)result;
        }
        return pc;
    }
}
