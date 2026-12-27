// SPDX-License-Identifier: BSD-3-Clause
// Word descrambling from MAME generalplus_gpl951xx.cpp, copyright David Haywood.
using System.Runtime.InteropServices;

namespace GeneralPlus.Core.Storage;

/// <summary>
/// The scrambled data lines of some boards' ROMs: an XOR with a per-board key, then a
/// bit permutation all known boards share.
/// </summary>
internal static class WordScrambling
{
    private static readonly int[] BitOrder = [3, 1, 11, 9, 6, 14, 0, 2, 8, 7, 13, 15, 4, 5, 12, 10];

    public static ushort Decode(ushort word, ushort key)
    {
        int source = word ^ key;
        int result = 0;
        foreach (int bit in BitOrder)
        {
            result = (result << 1) | ((source >> bit) & 1);
        }
        return (ushort)result;
    }

    /// <summary>The image as the chip reads it; an odd last byte stays as it is.</summary>
    public static byte[] Decode(ReadOnlySpan<byte> image, ushort key)
    {
        // Images have millions of words, so every value is decoded only once.
        var values = new ushort[0x10000];
        for (int value = 0; value < values.Length; value++)
        {
            values[value] = Decode((ushort)value, key);
        }
        byte[] decoded = image.ToArray();
        // Words are little-endian in the image, as on every supported host.
        foreach (ref ushort word in MemoryMarshal.Cast<byte, ushort>(decoded.AsSpan()))
        {
            word = values[word];
        }
        return decoded;
    }
}
