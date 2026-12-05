// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Traces.Divergence;

public sealed record MemoryDifference(string Space, uint Address, ushort Expected, ushort Actual);
