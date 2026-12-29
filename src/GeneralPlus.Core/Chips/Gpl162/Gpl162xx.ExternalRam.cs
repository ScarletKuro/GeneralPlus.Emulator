// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl162;

// RAM on the chip select after the ROM's. Firmware copies its program there and
// draws its pictures into it.
public sealed partial class Gpl162xx
{
    // Chip select 1 starts where chip select 0 ends, which firmware sets to the largest ROM one can hold.
    private const uint ExternalRamStart = ExternalStart + (SmallestRomBank / 2);

    /// <summary>The most RAM a board can have next to its ROM, in bytes: what one chip select reaches.</summary>
    public const int MaximumExternalRamSize = 8 * 1024 * 1024;

    private readonly uint _externalRamWords;

    /// <summary>The words of RAM a board adds.</summary>
    private static uint ExternalRamWords(int size, int romSize, CartridgeFormat format)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(size);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size, MaximumExternalRamSize);
        if (size != 0 && (format != CartridgeFormat.Rom || romSize > SmallestRomBank))
        {
            throw new ArgumentException("Only a board that starts from a ROM of up to 8 MiB can add RAM.", nameof(size));
        }
        return (uint)size / 2;
    }

    private bool IsExternalRam(uint physical) => physical - ExternalRamStart < _externalRamWords;

    private Span<ushort> ExternalRam => _memory.AsSpan((int)ExternalRamStart, (int)_externalRamWords);
}
