// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Debugging;

/// <summary>A word a memory search has kept.</summary>
/// <param name="Address">Its word address.</param>
/// <param name="Before">Its value at the last search command.</param>
/// <param name="Now">Its value now.</param>
public readonly record struct MemoryMatch(uint Address, ushort Before, ushort Now);
