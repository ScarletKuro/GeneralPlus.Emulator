// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Traces.Divergence;

/// <summary>One word that differs between the expected and actual frame.</summary>
/// <param name="Space"><c>memory</c>, <c>palette</c> or <c>sprites</c>.</param>
/// <param name="Address">Word index within the space.</param>
/// <param name="Expected">The baseline's value.</param>
/// <param name="Actual">The run's value.</param>
public sealed record MemoryDifference(string Space, uint Address, ushort Expected, ushort Actual);
