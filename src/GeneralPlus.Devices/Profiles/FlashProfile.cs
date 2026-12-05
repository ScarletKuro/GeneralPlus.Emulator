// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>
/// The JEDEC identity the board's SPI flash returns to the ID command; the
/// density byte follows the ROM size.
/// </summary>
public sealed record FlashProfile
{
    /// <summary>JEDEC manufacturer ID byte; defaults to 0xC2.</summary>
    /// <remarks>
    /// The value 0xC8 also enables that vendor's writable status and
    /// configuration registers.
    /// </remarks>
    public byte ManufacturerId { get; init; } = 0xc2;
    /// <summary>JEDEC memory-type byte; defaults to 0x20.</summary>
    public byte MemoryType { get; init; } = 0x20;
}
