// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Debugging;

/// <summary>The instructions a stepped run executed, in order, and how it ended.</summary>
public sealed record DebugTrace(DebugStop Stop, DebugTraceStep[] Steps);
