// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>Decoded opcode shape, selecting the handler without re-decoding fields.</summary>
internal enum InstructionForm : byte
{
    /// <summary>Handled by the generic decoder.</summary>
    Other,
    /// <summary>Conditional relative jump.</summary>
    Jump,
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
    /// <summary>ALU operation with [DS:r].</summary>
    AluIndirectDs,
}
