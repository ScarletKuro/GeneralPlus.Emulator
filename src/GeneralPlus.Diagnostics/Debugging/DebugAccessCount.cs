// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Debugging;

/// <summary>How many times the CPU read or wrote one hardware register.</summary>
public sealed record DebugAccessCount(uint Address, bool Write, long Count);
