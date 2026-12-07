// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Diagnostics.Disassembly;
using GeneralPlus.Diagnostics.Traces;

namespace GeneralPlus.Diagnostics.Debugging;

/// <summary>One traced instruction, decoded before it ran, and the data accesses it made.</summary>
/// <param name="Instruction">The instruction as memory held it before it executed.</param>
/// <param name="Accesses">Its reads and writes in order, without the fetches of its own words; an interrupt entry it triggered adds its stack writes.</param>
public sealed record DebugTraceStep(DisassembledInstruction Instruction, HardwareEvent[] Accesses);
