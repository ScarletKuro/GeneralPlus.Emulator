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
    // The XOR keys known from board families' dumps. The one
    // that turns the first words into the flash header decodes the image.
    private static readonly ushort[] Keys = [0xdd0d, 0xc8a9];

    internal static ReadOnlySpan<byte> Signature => "GP-SPIF-HEADER--0123456789abcdef"u8;

    /// <summary>The image with scrambled SPI words decoded; images already in SoC order are returned as is.</summary>
    public static byte[] Normalize(byte[] image)
    {
        return HeaderKey(image) is > 0 and ushort key ? WordScrambling.Decode(image, key) : image;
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
            ushort word = WordScrambling.Decode((ushort)(image[offset] | (image[offset + 1] << 8)), key);
            if ((byte)word != signature[offset] || (byte)(word >> 8) != signature[offset + 1])
            {
                return false;
            }
        }
        return true;
    }
}
