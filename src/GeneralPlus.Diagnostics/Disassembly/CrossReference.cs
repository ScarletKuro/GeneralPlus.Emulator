// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Disassembly;

/// <summary>An instruction that may refer to an address.</summary>
/// <param name="Instruction">The instruction, decoded from memory.</param>
/// <param name="Kind">How it refers to the address.</param>
public sealed record CrossReference(DisassembledInstruction Instruction, CrossReferenceKind Kind);
