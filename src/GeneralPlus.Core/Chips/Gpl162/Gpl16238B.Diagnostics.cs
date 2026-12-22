// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Chips.Gpl162;

// Views for diagnostics: reading them has no effect on the machine.
public sealed partial class Gpl16238B
{
    /// <summary>Optional observer of hardware register accesses by CPU and DMA: word address, value and write flag.</summary>
    public Action<uint, ushort, bool>? RegisterAccessed { get; set; }

    /// <summary>All memory words; hardware registers hold their last stored word.</summary>
    public ReadOnlySpan<ushort> Memory => _memory;

    /// <summary>All palette banks.</summary>
    public ReadOnlySpan<ushort> Palette => _palette;

    /// <summary>All sprite banks.</summary>
    public ReadOnlySpan<ushort> Sprites => _sprites;

    /// <summary>Contents of the connected EEPROM; empty without one.</summary>
    public ReadOnlySpan<byte> StorageContents => _eeprom is null ? [] : _eeprom.Contents;
}
