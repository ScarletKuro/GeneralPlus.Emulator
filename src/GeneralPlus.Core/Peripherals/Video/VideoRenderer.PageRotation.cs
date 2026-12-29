// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Peripherals.Video;

// Rotation and zoom of whole tile pages.
public sealed partial class VideoRenderer
{
    // Cosine and sine count in 1/1024 map pixels per screen pixel.
    private const int RotationShift = 10;

    // Bit 12 scales the signed 12-bit value by 64, for pages shrunk to less than half.
    private const int CoarseRotation = 0x1000;
    private const int CoarseRotationShift = 6;

    /// <summary>Decodes a page's cosine or sine register to 1/1024 map pixels per screen pixel.</summary>
    /// <param name="value">Register value.</param>
    /// <returns>The signed step.</returns>
    internal static int RotationStep(ushort value)
    {
        int step = ((value & 0xfff) ^ 0x800) - 0x800;
        return (value & CoarseRotation) != 0 ? step << CoarseRotationShift : step;
    }

    /// <summary>
    /// Draws a line of a turned or zoomed tile page (control bit 5 of text layers 3 and 4).
    /// The page's position registers name the map pixel shown at the screen point in its
    /// offset registers, and the page turns and grows about that point.
    /// </summary>
    /// <remarks>
    /// The number format is the vendor libraries': they divide both values by the zoom and
    /// store larger results in units of 64. Firmware and the vendor's demonstration give
    /// position and offset the same value, the middle of the picture. Which of the two is the
    /// map's point, the clockwise direction, chosen to match sprites, and rounding down
    /// between map pixels are assumed.
    /// </remarks>
    private void DrawRotatedLine(int screenWidth, uint scanline, ReadOnlySpan<ushort> scroll, int cosine, int sine,
        int totalWidth, uint yMask, int tileWidth, int tileHeight, uint tileMap, uint extraMap,
        uint attributes, uint control, uint graphics, int bitsPerPixel, int wordsPerRow, int wordsPerTile,
        ReadOnlySpan<ushort> palette, byte blendLevel)
    {
        Span<ushort> row = stackalloc ushort[LargestTile];
        int tilesPerRow = totalWidth / tileWidth;
        int dx = -scroll[2];
        int dy = (int)scanline - scroll[3];
        int column = (dx * cosine) + (dy * sine) + (scroll[0] << RotationShift);
        int line = (dy * cosine) - (dx * sine) + (scroll[1] << RotationShift);
        int decodedColumn = -1;
        int decodedLine = -1;
        bool visible = false;
        bool blend = false;
        bool flipX = false;
        uint paletteOffset = 0;
        for (int x = 0; x < screenWidth; x++, column += cosine, line -= sine)
        {
            int mapColumn = (column >> RotationShift) & (totalWidth - 1);
            int mapLine = (line >> RotationShift) & (int)yMask;
            int tileX = mapColumn / tileWidth;
            if (tileX != decodedColumn || mapLine != decodedLine)
            {
                decodedColumn = tileX;
                decodedLine = mapLine;
                uint tileAddress = (uint)(tileX + (tilesPerRow * (mapLine / tileHeight)));
                uint tile = (control & 4) != 0 ? ReadMemory(tileMap) : ReadMemory(tileMap + tileAddress);
                visible = tile != 0 || (_videoControl & 2) == 0;
                if (visible)
                {
                    ReadTileAttributes(extraMap, tileAddress, bitsPerPixel, attributes, control, ref tile,
                        out uint tileAttributes, out uint tileControl, out paletteOffset);
                    blend = (tileControl & 0x100) != 0;
                    flipX = (tileAttributes & 4) != 0;
                    DecodeTileRow(graphics, tile, (uint)(mapLine % tileHeight), (tileAttributes & 8) != 0, tileHeight,
                        tileWidth, bitsPerPixel, wordsPerRow, wordsPerTile, row);
                }
            }
            if (visible)
            {
                int pixel = mapColumn & (tileWidth - 1);
                Plot(x, palette[(int)(paletteOffset + row[flipX ? tileWidth - 1 - pixel : pixel])], blend, blendLevel);
            }
        }
    }
}
