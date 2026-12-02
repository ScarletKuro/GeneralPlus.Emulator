// SPDX-License-Identifier: BSD-3-Clause
// SPI word descrambling from MAME generalplus_gpl951xx.cpp, copyright David Haywood.
namespace GeneralPlus.Core.Storage;

/// <summary>
/// Cartridge images as the SoC reads them. Some boards (the Basic Fun mini
/// arcades) store SPI words scrambled; a dump must be decoded before the
/// machine can boot from it.
/// </summary>
public static class SpiImageEncoding
{
    private static readonly int[] BitOrder = [3, 1, 11, 9, 6, 14, 0, 2, 8, 7, 13, 15, 4, 5, 12, 10];

    /// <summary>The image with scrambled SPI words decoded; images already in SoC order are returned as is.</summary>
    public static byte[] Normalize(byte[] image)
    {
        ReadOnlySpan<byte> signature = "GP-SPIF-HEADER--0123456789abcdef"u8;
        if (image.Length < signature.Length || image.AsSpan(0, signature.Length).SequenceEqual(signature))
        {
            return image;
        }
        for (int offset = 0; offset < signature.Length; offset += 2)
        {
            ushort word = DecodeWord((ushort)(image[offset] | (image[offset + 1] << 8)));
            if ((byte)word != signature[offset] || (byte)(word >> 8) != signature[offset + 1])
            {
                return image;
            }
        }
        var decoded = new byte[image.Length];
        for (int offset = 0; offset < image.Length; offset += 2)
        {
            ushort word = DecodeWord((ushort)(image[offset] | (image[offset + 1] << 8)));
            decoded[offset] = (byte)word;
            decoded[offset + 1] = (byte)(word >> 8);
        }
        return decoded;
    }

    private static ushort DecodeWord(ushort word)
    {
        int source = word ^ 0xdd0d;
        int result = 0;
        foreach (int bit in BitOrder)
        {
            result = (result << 1) | ((source >> bit) & 1);
        }
        return (ushort)result;
    }
}
