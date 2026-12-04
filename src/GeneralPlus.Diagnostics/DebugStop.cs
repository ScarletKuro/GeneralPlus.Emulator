// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics;

/// <summary>Why and where a debugger run stopped.</summary>
/// <param name="CallStack">Return addresses of the calls in progress, innermost first, as the session stepped them; see <see cref="DebugSession.CallStack"/>.</param>
public sealed record DebugStop(string Reason, int Steps, uint ProgramCounter, ulong Instructions, ulong Cycles,
    HardwareEvent? Access, DisassembledInstruction[] RecentInstructions, uint[] CallStack);
