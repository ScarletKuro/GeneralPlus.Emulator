// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json.Serialization;

namespace GeneralPlus.Core.Storage;

/// <summary>The storage a cartridge boots from, recognized from its original bytes.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CartridgeFormat>))]
public enum CartridgeFormat
{
    /// <summary>GPL951xx SPI flash, direct or scrambled, that the chip executes in place.</summary>
    Spi,

    /// <summary>Small-page NAND with spare bytes.</summary>
    Nand,

    /// <summary>Parallel ROM that the chip executes in place, without a boot header.</summary>
    Rom,

    /// <summary>GPL162xx SPI flash, whose boot header has the chip copy a loader into RAM.</summary>
    SerialFlash
}
