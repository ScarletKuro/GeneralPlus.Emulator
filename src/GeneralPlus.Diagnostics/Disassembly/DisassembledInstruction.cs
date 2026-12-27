// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Disassembly;

/// <summary>One decoded instruction.</summary>
/// <param name="Address">Word address of the first word.</param>
/// <param name="Words">The instruction's words, one to three.</param>
/// <param name="Text">Assembly text in the format of the MAME reference.</param>
/// <param name="Flow">Where the CPU goes after it.</param>
/// <param name="Target">Address a relative jump, call or far jump transfers control to; null otherwise.</param>
/// <param name="Memory">Memory named by a 16-bit address in the instruction; null for other forms, and with DS, which is not known here.</param>
/// <param name="Number">A 16-bit number in the instruction; null without one.</param>
public sealed record DisassembledInstruction(
    uint Address,
    ushort[] Words,
    string Text,
    InstructionFlow Flow = InstructionFlow.Next,
    uint? Target = null,
    MemoryOperand? Memory = null,
    ushort? Number = null);
