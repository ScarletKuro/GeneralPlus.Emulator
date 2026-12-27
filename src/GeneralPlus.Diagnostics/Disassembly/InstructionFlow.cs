// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Disassembly;

/// <summary>Where the CPU goes after an instruction.</summary>
/// <remarks>Changing the code segment through SR, or moving PC as a pointer, counts as going to the next instruction.</remarks>
public enum InstructionFlow : byte
{
    /// <summary>To the next instruction.</summary>
    Next,

    /// <summary>To the next instruction or a near address, by the flags.</summary>
    Branch,

    /// <summary>Always to a near address.</summary>
    NearJump,

    /// <summary>To the full address in the instruction.</summary>
    FarJump,

    /// <summary>To an address in registers or memory.</summary>
    CalculatedJump,

    /// <summary>Into a function at the full address in the instruction.</summary>
    Call,

    /// <summary>Into a function at an address in registers.</summary>
    CalculatedCall,

    /// <summary>To an address from the stack.</summary>
    Return
}
