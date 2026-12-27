// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Code;

/// <summary>How an instruction continues somewhere that is worth recording.</summary>
internal enum CodeFlowKind : byte
{
    None,

    /// <summary>A call to the address in the instruction.</summary>
    Call,

    /// <summary>A call to an address in registers.</summary>
    CalculatedCall,

    /// <summary>A jump to the full address in the instruction.</summary>
    Jump,

    /// <summary>A jump to an address in registers or memory.</summary>
    CalculatedJump
}
