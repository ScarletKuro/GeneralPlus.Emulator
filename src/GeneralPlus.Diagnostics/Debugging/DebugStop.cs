// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Diagnostics.Disassembly;
using GeneralPlus.Diagnostics.Traces;

namespace GeneralPlus.Diagnostics.Debugging;

/// <summary>Why and where a debugger run stopped.</summary>
/// <param name="Reason"><c>limit</c>, <c>breakpoint</c>, <c>watchpoint</c>, <c>interrupt</c> or <c>frames</c>.</param>
/// <param name="Steps">Scheduler steps stepped; frames run at full speed are not stepped and add none.</param>
/// <param name="ProgramCounter">The PC at the stop: the next instruction to execute.</param>
/// <param name="Instructions">Instructions the machine has executed in total.</param>
/// <param name="Cycles">Master ticks the machine has run in total.</param>
/// <param name="Frame">Frames completed when the run stopped.</param>
/// <param name="Access">The access that hit a watchpoint; null for other stops.</param>
/// <param name="RecentInstructions">The last instructions stepped, oldest first.</param>
/// <param name="CallStack">Return addresses of the calls in progress, innermost first, as the session stepped them; see <see cref="DebugSession.CallStack"/>.</param>
/// <param name="Interrupt">The interrupt of <see cref="DebugSession.Interrupts"/> the CPU just entered, by <see cref="InterruptLine"/> name; null for none.</param>
public sealed record DebugStop(string Reason, long Steps, uint ProgramCounter, ulong Instructions, ulong Cycles, ulong Frame,
    HardwareEvent? Access, DisassembledInstruction[] RecentInstructions, uint[] CallStack, string? Interrupt = null);
