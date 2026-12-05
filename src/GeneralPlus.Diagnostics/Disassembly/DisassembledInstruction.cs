// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Disassembly;

/// <summary>One decoded instruction.</summary>
/// <param name="Address">Word address of the first word.</param>
/// <param name="Words">The instruction's words, one to three.</param>
/// <param name="Text">Assembly text in the format of the MAME reference.</param>
/// <param name="Target">Address a relative jump, call or far jump transfers control to; null otherwise.</param>
public sealed record DisassembledInstruction(uint Address, ushort[] Words, string Text, uint? Target = null);
