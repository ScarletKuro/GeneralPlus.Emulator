// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Hardware;

/// <summary>Returns the value firmware reads from a hardware register.</summary>
public delegate ushort RegisterReader(uint address);
