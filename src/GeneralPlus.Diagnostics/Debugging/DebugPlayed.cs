// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Debugging;

/// <summary>A scenario played in the debugger: frames completed of the scenario's total, and where it stopped.</summary>
public sealed record DebugPlayed(int Frames, int Total, DebugStop Stop);
