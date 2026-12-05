// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>One executed instruction of a recorded loop iteration and the span of its data accesses.</summary>
/// <param name="Address">Word address of the instruction.</param>
/// <param name="FirstAccess">Index of its first access in the iteration's access list.</param>
/// <param name="AccessCount">Number of data accesses it made.</param>
internal readonly record struct LoopInstruction(uint Address, int FirstAccess, int AccessCount);
