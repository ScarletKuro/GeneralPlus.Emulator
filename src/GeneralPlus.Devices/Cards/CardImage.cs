// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Text;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

/// <summary>Validates an imported expansion-card image without rewriting its contents.</summary>
/// <remarks>
/// The format: a 4 KiB header whose first word is the sector count minus one,
/// second word a 16-bit sum of every data word, signature texts the device
/// profile names, and at 64 an MD5 digest of the first 64 bytes; then a package
/// directory (0x3232, a count and 16-byte entries of offset and length).
/// </remarks>
public static class CardImage
{
    /// <summary>Maximum supported card file size.</summary>
    public const int MaximumSize = 0x400000;

    /// <summary>Validate the integrity header, signatures, sector checksum and package directory.</summary>
    /// <param name="image">The card image.</param>
    /// <param name="slot">The slot whose header signatures the image must carry.</param>
    public static void Validate(ReadOnlySpan<byte> image, CardSlotProfile slot)
    {
        if (image.Length is < 0x20000 or > MaximumSize || (image.Length & (image.Length - 1)) != 0
            || (BinaryPrimitives.ReadUInt16LittleEndian(image) + 1) * 4096 != image.Length
            || !Signed(image, slot.Signatures))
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
        if (packages is < 1 or > 255 || 4100 + (packages * 16) > image.Length)
        {
            throw new InvalidDataException("The card package count is invalid.");
        }
        for (int i = 0; i < packages; i++)
        {
            ReadOnlySpan<byte> entry = image[(4100 + (i * 16))..];
            uint offset = BinaryPrimitives.ReadUInt32LittleEndian(entry[4..]);
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]);
            if (offset > image.Length - 4096 || length > image.Length - 4096 - offset)
            {
                throw new InvalidDataException("A card package extends beyond the image.");
            }
        }
    }

    private static bool Signed(ReadOnlySpan<byte> image, IReadOnlyList<CardSignature> signatures)
    {
        foreach (CardSignature signature in signatures)
        {
            if (!image.Slice(signature.Offset, signature.Text.Length).SequenceEqual(Encoding.ASCII.GetBytes(signature.Text)))
            {
                return false;
            }
        }
        return signatures.Count > 0;
    }
}
