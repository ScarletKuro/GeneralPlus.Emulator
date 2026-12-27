// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Disassembly;

/// <summary>How an instruction refers to an address.</summary>
public enum CrossReferenceKind
{
    /// <summary>Calls it.</summary>
    Call,

    /// <summary>Jumps to it.</summary>
    Jump,

    /// <summary>Reads it.</summary>
    Read,

    /// <summary>Writes it.</summary>
    Write,

    /// <summary>Reads it and writes it back, as the bit operations do.</summary>
    Modify,

    /// <summary>Holds the same number as an operand: a pointer to it, or a plain number.</summary>
    Number
}
