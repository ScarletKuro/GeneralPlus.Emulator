// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json.Serialization;

namespace GeneralPlus.Core.Storage;

/// <summary>The storage a cartridge boots from. How it boots depends on the chip as well.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CartridgeFormat>))]
public enum CartridgeFormat
{
    /// <summary>Serial flash on the SPI bus.</summary>
    Spi,

    /// <summary>Small-page NAND with spare bytes.</summary>
    Nand,

    /// <summary>Parallel ROM that the chip executes in place, without a boot header.</summary>
    Rom
}
