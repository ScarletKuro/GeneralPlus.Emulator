// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;

namespace GeneralPlus.Devices;

/// <summary>Validates an imported expansion-card image without rewriting its contents.</summary>
public static class CardImage
{
    /// <summary>Maximum supported card file size.</summary>
    public const int MaximumSize = 0x400000;

    /// <summary>Validate the integrity header, sector checksum and package directory.</summary>
    public static void Validate(ReadOnlySpan<byte> image)
    {
        if (image.Length is < 0x20000 or > MaximumSize || (image.Length & (image.Length - 1)) != 0
            || (BinaryPrimitives.ReadUInt16LittleEndian(image) + 1) * 4096 != image.Length
            || !image.Slice(16, 16).SequenceEqual("BANDAINTPD_0_0_0"u8)
            || !image.Slice(32, 16).SequenceEqual("TAMASUMA_TIM0000"u8))
        {
            throw new InvalidDataException("This file is not a supported expansion card image.");
        }
        if (!CardHeaderChecksum.Compute(image[..64]).AsSpan().SequenceEqual(image.Slice(64, 16)))
        {
            throw new InvalidDataException("The card header checksum is invalid.");
        }
        ushort checksum = 0;
        for (int i = 4096; i < image.Length; i += 2)
        {
            checksum = unchecked((ushort)(checksum + BinaryPrimitives.ReadUInt16LittleEndian(image[i..])));
        }
        if (checksum != BinaryPrimitives.ReadUInt16LittleEndian(image[2..]))
        {
            throw new InvalidDataException("The card data checksum is invalid.");
        }
        if (BinaryPrimitives.ReadUInt16LittleEndian(image[4096..]) != 0x3232)
        {
            throw new InvalidDataException("The card package directory is invalid.");
        }
        int packages = BinaryPrimitives.ReadUInt16LittleEndian(image[4098..]);
        if (packages is < 1 or > 255 || 4100 + packages * 16 > image.Length)
        {
            throw new InvalidDataException("The card package count is invalid.");
        }
        for (int i = 0; i < packages; i++)
        {
            ReadOnlySpan<byte> entry = image[(4100 + i * 16)..];
            uint offset = BinaryPrimitives.ReadUInt32LittleEndian(entry[4..]);
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]);
            if (offset > image.Length - 4096 || length > image.Length - 4096 - offset)
            {
                throw new InvalidDataException("A card package extends beyond the image.");
            }
        }
    }
}
