// SPDX-License-Identifier: BSD-3-Clause
// SPI word descrambling from MAME generalplus_gpl951xx.cpp, copyright David Haywood.
namespace GeneralPlus.Core.Storage;

/// <summary>
/// Cartridge images as the SoC reads them. Some boards store SPI words
/// scrambled (an XOR with a per-board key, then a fixed bit permutation); a
/// dump must be decoded before the machine can boot from it.
/// </summary>
public static class SpiImageEncoding
{
    private static readonly int[] BitOrder = [3, 1, 11, 9, 6, 14, 0, 2, 8, 7, 13, 15, 4, 5, 12, 10];

    // The XOR keys known from board families' dumps. The one
    // that turns the first words into the flash header decodes the image.
    private static readonly ushort[] Keys = [0xdd0d, 0xc8a9];

    internal static ReadOnlySpan<byte> Signature => "GP-SPIF-HEADER--0123456789abcdef"u8;

    /// <summary>The image with scrambled SPI words decoded; images already in SoC order are returned as is.</summary>
    public static byte[] Normalize(byte[] image)
    {
        return HeaderKey(image) is > 0 and ushort key ? Decode(image, key) : image;
    }

    // Zero denotes a plain header. Detection never copies or decodes the full image.
    internal static ushort? HeaderKey(ReadOnlySpan<byte> image)
    {
        if (image.Length < Signature.Length)
        {
            return null;
        }
        if (image.StartsWith(Signature))
        {
            return 0;
        }
        foreach (ushort key in Keys)
        {
            if (DecodesHeader(image, Signature, key))
            {
                return key;
            }
        }
        return null;
    }

    private static bool DecodesHeader(ReadOnlySpan<byte> image, ReadOnlySpan<byte> signature, ushort key)
    {
        for (int offset = 0; offset < signature.Length; offset += 2)
        {
            ushort word = DecodeWord((ushort)(image[offset] | (image[offset + 1] << 8)), key);
            if ((byte)word != signature[offset] || (byte)(word >> 8) != signature[offset + 1])
            {
                return false;
            }
        }
        return true;
    }

    private static byte[] Decode(byte[] image, ushort key)
    {
        var decoded = new byte[image.Length];
        if ((image.Length & 1) != 0)
        {
            decoded[^1] = image[^1];
        }
        for (int offset = 0; offset + 1 < image.Length; offset += 2)
        {
            ushort word = DecodeWord((ushort)(image[offset] | (image[offset + 1] << 8)), key);
            decoded[offset] = (byte)word;
            decoded[offset + 1] = (byte)(word >> 8);
        }
        return decoded;
    }

    private static ushort DecodeWord(ushort word, ushort key)
    {
        int source = word ^ key;
        int result = 0;
        foreach (int bit in BitOrder)
        {
            result = (result << 1) | ((source >> bit) & 1);
        }
        return (ushort)result;
    }
}
