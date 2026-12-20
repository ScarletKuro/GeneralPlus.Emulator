// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.External;

namespace GeneralPlus.Core.Storage;

/// <summary>A single read of a cartridge, retaining its path for save destination checks.</summary>
public sealed class CartridgeFile
{
    internal string SourcePath { get; }
    internal byte[] Image { get; }

    /// <summary>The original dump, before any decoding, for board identification.</summary>
    public ReadOnlySpan<byte> Contents => Image;

    /// <summary>Reads a supported SPI image once for both identification and boot.</summary>
    public CartridgeFile(string path)
    {
        SourcePath = Path.GetFullPath(path);
        long size = new FileInfo(SourcePath).Length;
        if (!SpiFlash.IsSupportedCapacity(size))
        {
            throw new InvalidDataException("SPI flash images must have a power-of-two size from 1 to 32 MiB.");
        }
        Image = PersistentSession.ReadExact(SourcePath, (int)size);
    }
}
