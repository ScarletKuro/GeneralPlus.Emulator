// SPDX-License-Identifier: GPL-2.0-or-later

namespace GeneralPlus.Debug;

/// <summary>The memory result: words read from a word address, without side effects.</summary>
public sealed record DebugMemory(uint Address, ushort[] Words);
