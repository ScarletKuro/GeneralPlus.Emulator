// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Hardware;

/// <summary>
/// Applies a firmware write to a hardware register. The new value is already
/// stored; the writer may replace it (for example to clear acknowledged bits).
/// </summary>
public delegate void RegisterWriter(uint address, ushort old, ushort value);
