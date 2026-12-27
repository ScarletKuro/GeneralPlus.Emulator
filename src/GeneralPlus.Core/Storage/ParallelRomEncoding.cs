// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl162;

namespace GeneralPlus.Core.Storage;

/// <summary>
/// Parallel ROMs as the chip reads them. Some boards scramble the data lines, so a
/// dump must be decoded before the chip can start from it. A ROM has no header:
/// valid vectors tell which key is right.
/// </summary>
public static class ParallelRomEncoding
{
    private const ushort Plain = 0;

    // The XOR keys known from board families' dumps.
    private static readonly ushort[] Keys = [0x3b90];

    /// <summary>The image with scrambled words decoded; one the chip starts from as it is, or not at all, is returned unchanged.</summary>
    public static byte[] Normalize(byte[] image)
    {
        return Key(image) is > Plain and ushort key ? WordScrambling.Decode(image, key) : image;
    }

    /// <summary>The key whose decoding gives valid vectors, zero for a plain image, or null if none does.</summary>
    internal static ushort? Key(ReadOnlySpan<byte> image)
    {
        if (Gpl162xx.HasValidVectors(image, static word => word))
        {
            return Plain;
        }
        foreach (ushort key in Keys)
        {
            if (Gpl162xx.HasValidVectors(image, word => WordScrambling.Decode(word, key)))
            {
                return key;
            }
        }
        return null;
    }
}
