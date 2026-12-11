// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Compilation;

/// <summary>
/// Stack-machine operations without immediates, as WebAssembly defines them:
/// integers are two's complement, shifts take the count modulo the width, and
/// comparisons push 1 or 0 as a 32-bit integer.
/// </summary>
public enum StackOp
{
    /// <summary>Starts the else branch of the innermost <see cref="CodeEmitter.If"/>.</summary>
    Else,

    /// <summary>Ends the innermost block, loop or if.</summary>
    End,

    /// <summary>1 when the 32-bit value is zero.</summary>
    I32Eqz,
    /// <summary>1 when two 32-bit values are equal.</summary>
    I32Eq,
    /// <summary>1 when two 32-bit values differ.</summary>
    I32Ne,
    /// <summary>1 when the first 32-bit value is less, signed.</summary>
    I32LtS,
    /// <summary>1 when the first 32-bit value is less, unsigned.</summary>
    I32LtU,
    /// <summary>1 when the first 32-bit value is greater or equal, unsigned.</summary>
    I32GeU,
    /// <summary>32-bit sum; with an address first, an address.</summary>
    I32Add,
    /// <summary>32-bit difference.</summary>
    I32Sub,
    /// <summary>Low 32 bits of the product.</summary>
    I32Mul,
    /// <summary>Bitwise and.</summary>
    I32And,
    /// <summary>Bitwise or.</summary>
    I32Or,
    /// <summary>Bitwise exclusive or.</summary>
    I32Xor,
    /// <summary>Shift left.</summary>
    I32Shl,
    /// <summary>Arithmetic shift right.</summary>
    I32ShrS,
    /// <summary>Logical shift right.</summary>
    I32ShrU,

    /// <summary>The low 16 bits, sign-extended.</summary>
    I32Extend16S,

    /// <summary>1 when the first 64-bit value is less, signed.</summary>
    I64LtS,
    /// <summary>1 when the first 64-bit value is greater or equal, signed.</summary>
    I64GeS,
    /// <summary>64-bit sum.</summary>
    I64Add,
    /// <summary>64-bit difference.</summary>
    I64Sub,

    /// <summary>The low 32 bits of a 64-bit value.</summary>
    I32WrapI64,
    /// <summary>A 32-bit value sign-extended to 64 bits.</summary>
    I64ExtendI32S,
    /// <summary>A 32-bit value zero-extended to 64 bits.</summary>
    I64ExtendI32U,
}
