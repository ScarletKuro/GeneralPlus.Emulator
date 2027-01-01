// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>
/// The form of a decoded block instruction, which selects its handler body in
/// the block executor's switch. The ALU operation comes from the opcode. Block
/// compilers translate by it (<see cref="Compilation.BlockInstruction"/>).
/// </summary>
public enum BlockInstructionKind : byte
{
    /// <summary>ALU operation with [BP + imm6].</summary>
    AluBpOffset,
    /// <summary>ALU operation with a 6-bit immediate.</summary>
    AluImmediate6,
    /// <summary>ALU operation with a register operand.</summary>
    AluRegister,
    /// <summary>ALU operation with a 16-bit immediate, the second word.</summary>
    AluImmediate16,
    /// <summary>ALU operation with [imm16], the second word.</summary>
    AluDirect16,
    /// <summary>Store of an ALU result to [imm16], the second word.</summary>
    AluStoreDirect16,
    /// <summary>ALU operation with [r] or [DS:r], optionally pre/post incremented or decremented.</summary>
    AluIndirect,
    /// <summary>ALU operation with [imm6].</summary>
    AluDirect6,
    /// <summary>Conditional relative jump.</summary>
    Jump,
    /// <summary>Opcode group 0xfxxx other than calls, gotos and multiplies: DS/FR moves, interrupts and the like.</summary>
    ControlGroup0,
    /// <summary>Call to a 22-bit address.</summary>
    Call,
    /// <summary>push rA-n, [rB].</summary>
    Push,
    /// <summary>pop rA+1.., [rB].</summary>
    Pop,
    /// <summary>ALU operation with a shifted register operand.</summary>
    Shifted,
    /// <summary>Signed multiply.</summary>
    SignedMultiply,
    /// <summary>Goto a 22-bit address.</summary>
    Goto,
    /// <summary>Return: a pop that loads SR and PC.</summary>
    Return,
    /// <summary>Extended instruction with a register operand.</summary>
    ExtendedRegister,
    /// <summary>Extended instruction with a 6-bit immediate.</summary>
    ExtendedImmediate6,
    /// <summary>Extended push or pop of R8-R15 through a stack pointer in R0-R5; the extension word is the opcode.</summary>
    ExtendedStack,
    /// <summary>reti: return from an interrupt, which ends the block.</summary>
    InterruptReturn,
    /// <summary>Unsigned multiply (mul.uu): R4:R3 from two general registers.</summary>
    UnsignedMultiply,
    /// <summary>Extended ALU operation Ra = Rb op imm16; the extension word is the opcode, the third word the operand.</summary>
    ExtendedImmediate16,
    /// <summary>Bit test, set, clear or invert in a register or in the word at [r] or [DS:r]; only in blocks that are never compiled.</summary>
    BitOperation,
    /// <summary>The same in [imm16] or [DS:imm16], the second word; only in blocks that are never compiled.</summary>
    BitOperationDirect16,
}
