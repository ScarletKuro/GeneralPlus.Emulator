// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics;

/// <summary>
/// Members of the reference's <c>unsp_disassembler</c> base class that its
/// µ'nSP 2.0 subclass, the one the native tools use, never reaches: the ISA 1.0
/// fallbacks for groups 1.2 and 2.0 override, and the fixed opcode alignment.
/// Kept, uncalled, as docs/REFERENCE_AUDIT.md records.
/// </summary>
public static partial class UnspDisassembler
{
    /// <summary>ISA 1.0 has no extended group.</summary>
    private static int DecodeIsa10Extended(Output output)
    {
        output.Append("<UNKNOWN EXTENDED>");
        return 1;
    }

    /// <summary>ISA 1.0 decodes no group 14 instruction besides jumps.</summary>
    private static int DecodeIsa10Exxx(Output output)
    {
        output.Append("<DUNNO>");
        return 1;
    }

    /// <summary>Instructions start on any word.</summary>
    private static int OpcodeAlignment()
    {
        return 1;
    }
}
