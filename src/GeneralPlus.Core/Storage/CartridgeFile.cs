// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.External;

namespace GeneralPlus.Core.Storage;

/// <summary>A single read of a cartridge, retaining its path for save destination checks.</summary>
public sealed class CartridgeFile
{
    /// <summary>Supported raw NAND capacity including each page’s spare bytes.</summary>
    public const int RawNandSize = 131072 * SmallPageNand.PageSize;

    internal string SourcePath { get; }
    internal byte[] Image { get; }

    /// <summary>The original dump, before any decoding, for board identification.</summary>
    public ReadOnlySpan<byte> Contents => Image;

    /// <summary>Reads a supported SPI or raw NAND image once for both identification and boot.</summary>
    public CartridgeFile(string path)
    {
        SourcePath = Path.GetFullPath(path);
        long size = new FileInfo(SourcePath).Length;
        if (!SpiFlash.IsSupportedCapacity(size) && size != RawNandSize)
        {
            throw new InvalidDataException("Expected a power-of-two SPI image from 1 to 32 MiB or a 66 MiB raw NAND image.");
        }
        Image = PersistentSession.ReadExact(SourcePath, (int)size);
    }
}
