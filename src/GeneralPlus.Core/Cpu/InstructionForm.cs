// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>Decoded opcode shape, selecting the handler without re-decoding fields.</summary>
internal enum InstructionForm : byte
{
    /// <summary>Remaining ALU forms, handled by the generic decoder.</summary>
    Other,
    /// <summary>Conditional relative jump.</summary>
    Jump,
    /// <summary>Opcode group 0xfxxx: multiply, DS/FR moves, calls, interrupts and extended forms.</summary>
    ControlGroup,
    /// <summary>Opcode group 0xexxx: bit operations and shifts.</summary>
    BitGroup,
    /// <summary>push rA-n, [rB].</summary>
    Push,
    /// <summary>pop rA+1.., [rB], or reti.</summary>
    PopOrReturn,
    /// <summary>ALU operation with [BP + imm6].</summary>
    AluBpOffset,
    /// <summary>ALU operation with a 6-bit immediate.</summary>
    AluImmediate6,
    /// <summary>ALU operation with a register operand.</summary>
    AluRegister,
    /// <summary>ALU operation with a 16-bit immediate.</summary>
    AluImmediate16,
    /// <summary>ALU operation with [imm16].</summary>
    AluDirect16,
    /// <summary>Store to [imm16] of an ALU result.</summary>
    AluStoreDirect16,
    /// <summary>ALU operation with [r] or [DS:r], optionally pre/post incremented or decremented.</summary>
    AluIndirect,
    /// <summary>ALU operation with [imm6].</summary>
    AluDirect6,
}
