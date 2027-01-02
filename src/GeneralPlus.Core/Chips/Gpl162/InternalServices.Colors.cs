// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;

namespace GeneralPlus.Core.Chips.Gpl162;

// The ROM's table of what an LCD shows for each byte of a picture: three bits of red, three of
// green and two of blue. Programs that keep their pictures in bytes read it for every pixel.
internal sealed partial class InternalServices
{
    private const uint Colors = 0xf1a9;
    private const int ColorCount = 256;

    // The steps are uneven, to look even on the panel.
    private static ReadOnlySpan<byte> RedLevels => [0, 1, 3, 7, 12, 15, 26, 31];
    private static ReadOnlySpan<byte> GreenLevels => [0, 3, 6, 12, 21, 31, 42, 63];
    private static ReadOnlySpan<byte> BlueLevels => [0, 8, 16, 31];

    private void PlaceColors()
    {
        for (int color = 0; color < ColorCount; color++)
        {
            int pixel = (RedLevels[color >> 5] << 11) | (GreenLevels[(color >> 2) & 7] << 5) | BlueLevels[color & 3];
            // An LCD on eight lines takes the high byte first, and programs send the low one first.
            _machine.PlaceInternalRom(Colors + (uint)color, BinaryPrimitives.ReverseEndianness((ushort)pixel));
        }
    }
}
