// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Chips.Gpl162;

public sealed partial class Gpl162xx
{
    private readonly InternalServices? _services;

    /// <summary>Puts a word where the CPU sees the internal ROM, which it cannot write.</summary>
    internal void PlaceInternalRom(uint address, ushort word) => _memory[address] = word;
}
