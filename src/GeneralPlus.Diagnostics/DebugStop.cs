// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics;

public sealed record DebugStop(string Reason, int Steps, uint ProgramCounter, ulong Instructions, ulong Cycles,
    HardwareEvent? Access, DisassembledInstruction[] RecentInstructions);
