// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.External;

namespace GeneralPlus.Core.Storage;

/// <summary>A single read of a cartridge, retaining its path for save destination checks.</summary>
public sealed class CartridgeFile
{
    /// <summary>Supported raw NAND capacity including each page’s spare bytes.</summary>
    public const int RawNandSize = 131072 * SmallPageNand.PageSize;

    /// <summary>The largest supported image of any kind: a parallel ROM of 128 MiB.</summary>
    public const int MaximumSize = Gpl162xx.MaximumRomSize;

    private const int HeaderSize = 32;

    /// <summary>
    /// Identify the boot header without consulting the profile catalog; null without
    /// one, as on parallel ROMs and some SPI images.
    /// </summary>
    public static CartridgeFormat? DetectFormat(ReadOnlySpan<byte> image)
    {
        if (image.StartsWith(Gpl162xx.SerialFlashSignature))
        {
            return CartridgeFormat.SerialFlash;
        }
        if (image.StartsWith(SmallPageNand.Signature))
        {
            return CartridgeFormat.Nand;
        }
        return SpiImageEncoding.HeaderKey(image) is not null ? CartridgeFormat.Spi : null;
    }

    /// <summary>Identify a file's boot header without reading the whole image.</summary>
    public static CartridgeFormat? DetectFormat(string path)
    {
        using FileStream stream = File.OpenRead(path);
        Span<byte> header = stackalloc byte[HeaderSize];
        return DetectFormat(header[..stream.ReadAtLeast(header, HeaderSize, throwOnEndOfStream: false)]);
    }

    internal string SourcePath { get; }

    /// <summary>The original dump, before any decoding.</summary>
    public RomImage Image { get; }

    /// <summary>Reads a supported SPI, parallel ROM or raw NAND image once for both identification and boot.</summary>
    public CartridgeFile(string path)
    {
        SourcePath = Path.GetFullPath(path);
        long size = new FileInfo(SourcePath).Length;
        if (!SpiFlash.IsSupportedCapacity(size) && !Gpl162xx.IsSupportedRomSize(size) && size != RawNandSize)
        {
            throw new InvalidDataException("Expected a power-of-two SPI image from 1 to 32 MiB, a ROM image from 128 KiB to 8 MiB or a multiple of 8 MiB up to 128 MiB, or a 66 MiB raw NAND image.");
        }
        Image = new RomImage(SpiSession.ReadExact(SourcePath, (int)size));
    }
}
