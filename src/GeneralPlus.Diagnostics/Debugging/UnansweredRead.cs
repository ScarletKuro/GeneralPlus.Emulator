// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Debugging;

/// <summary>Reads of a hardware register that nothing in the model stands behind.</summary>
/// <param name="Address">The register's word address.</param>
/// <param name="Reads">How often firmware read it.</param>
/// <param name="FirstFrame">Frame count at the first read; a read watchpoint there finds the instruction.</param>
public sealed record UnansweredRead(uint Address, long Reads, ulong FirstFrame);
