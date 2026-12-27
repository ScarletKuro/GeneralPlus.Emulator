// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Disassembly;

/// <summary>Memory an instruction names by a 16-bit or six-bit address in its own words.</summary>
/// <param name="Address">Word address.</param>
/// <param name="Reads">Whether the instruction reads it.</param>
/// <param name="Writes">Whether the instruction writes it.</param>
public sealed record MemoryOperand(uint Address, bool Reads, bool Writes);
