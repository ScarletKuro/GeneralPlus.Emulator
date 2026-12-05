// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Diagnostics.Traces;

namespace GeneralPlus.Diagnostics.Debugging;

/// <summary>One watchpoint hit: the frame it fell in, the access, and the calls in progress.</summary>
public sealed record DebugHit(ulong Frame, HardwareEvent Access, uint[] CallStack);
