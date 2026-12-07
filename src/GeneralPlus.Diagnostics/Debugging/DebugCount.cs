// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Debugging;

/// <summary>How many times something happened at an address: instructions executed there, or in a region starting there.</summary>
public sealed record DebugCount(uint Address, long Count);
