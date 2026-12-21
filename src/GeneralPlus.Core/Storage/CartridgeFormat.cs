// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Storage;

/// <summary>Boot media recognized from the original cartridge bytes.</summary>
public enum CartridgeFormat
{
    /// <summary>Direct or scrambled SPI flash.</summary>
    Spi,
    /// <summary>Small-page NAND with spare bytes.</summary>
    Nand
}
