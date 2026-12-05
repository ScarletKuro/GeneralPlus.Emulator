// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Diagnostics.Disassembly;
using GeneralPlus.Diagnostics.Traces;

namespace GeneralPlus.Diagnostics.Debugging;

/// <summary>Why and where a debugger run stopped: limit, breakpoint, watchpoint or frames.</summary>
/// <param name="Steps">Scheduler steps stepped; frames run at full speed are not stepped and add none.</param>
/// <param name="Frame">Frames completed when the run stopped.</param>
/// <param name="CallStack">Return addresses of the calls in progress, innermost first, as the session stepped them; see <see cref="DebugSession.CallStack"/>.</param>
public sealed record DebugStop(string Reason, long Steps, uint ProgramCounter, ulong Instructions, ulong Cycles, ulong Frame,
    HardwareEvent? Access, DisassembledInstruction[] RecentInstructions, uint[] CallStack);
