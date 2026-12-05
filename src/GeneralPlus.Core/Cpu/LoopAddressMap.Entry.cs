// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

internal sealed partial class LoopAddressMap<T>
{
    /// <summary>A value and the generation that stored it; other generations' entries are empty.</summary>
    private readonly record struct Entry(uint Generation, T Value);
}
