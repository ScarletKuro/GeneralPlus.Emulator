// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics;

public sealed record HardwareEvent(ulong Cycles, uint? ProgramCounter, uint Address, ushort Value, bool Write);
