// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Debugging;

/// <summary>The watchpoint hits a run collected, and why it ended: count reached, breakpoint or limit.</summary>
public sealed record DebugHits(string Reason, long Steps, DebugHit[] Hits);
