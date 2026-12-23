// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Peripherals.Video;

// Horizontal compression.
public sealed partial class VideoRenderer
{
    // The scale at which a line keeps its width; 0x40 halves it and larger values widen it.
    private const int FullScale = 0x80;

    // The table's entries have nine bits.
    private const int ScaleMask = 0x1ff;

    // The column that stays in place, the middle of a 320-pixel line.
    private const int ScaleCentre = 160;

    // Tiles of the widest pages are up to 256 pixels wide.
    private const int LargestTile = 256;

    /// <summary>
    /// Draws a line of a horizontally compressed tile page (text control bit 5): the line
    /// is <paramref name="scale"/> / 128 of its width. Scroll and line movement shift the
    /// line before it is scaled about its middle.
    /// </summary>
    /// <remarks>
    /// The scale is documented in the SPG290 programming guide, whose picture of a road
    /// narrowing line by line keeps its middle at column 160. That line movement comes before
    /// scaling follows from firmware that shows a 480-pixel map from its first column at half
    /// width with a movement of 80: 160 + (80 - 160) * 2 = 0. Which source pixel a screen
    /// pixel takes between whole steps is assumed.
    /// </remarks>
    private void DrawCompressedLine(int screenWidth, ushort scale, int scroll, int totalWidth,
        int tileWidth, int tileHeight, uint tileY, uint tileLine, uint tileMap, uint extraMap,
        uint attributes, uint control, uint graphics, int bitsPerPixel, int wordsPerRow, int wordsPerTile,
        ReadOnlySpan<ushort> palette, byte blendLevel)
    {
        int divisor = scale & ScaleMask;
        if (divisor == 0)
        {
            return;
        }
        Span<ushort> row = stackalloc ushort[LargestTile];
        int tilesPerRow = totalWidth / tileWidth;
        int decoded = -1;
        bool visible = false;
        bool blend = false;
        bool flipX = false;
        uint paletteOffset = 0;
        for (int x = 0; x < screenWidth; x++)
        {
            int column = ScaleCentre + (int)Math.Floor((x + scroll - ScaleCentre) * (double)FullScale / divisor);
            column &= totalWidth - 1;
            int mapX = column / tileWidth;
            if (mapX != decoded)
            {
                decoded = mapX;
                uint tileAddress = (uint)mapX + (uint)tilesPerRow * tileY;
                uint tile = (control & 4) != 0 ? ReadMemory(tileMap) : ReadMemory(tileMap + tileAddress);
                visible = tile != 0 || (_videoControl & 2) == 0;
                if (visible)
                {
                    ReadTileAttributes(extraMap, tileAddress, bitsPerPixel, attributes, control, ref tile,
                        out uint tileAttributes, out uint tileControl, out paletteOffset);
                    blend = (tileControl & 0x100) != 0;
                    flipX = (tileAttributes & 4) != 0;
                    DecodeTileRow(graphics, tile, tileLine, (tileAttributes & 8) != 0, tileHeight, tileWidth,
                        bitsPerPixel, wordsPerRow, wordsPerTile, row);
                }
            }
            if (visible)
            {
                int pixel = column & (tileWidth - 1);
                Plot(x, palette[(int)(paletteOffset + row[flipX ? tileWidth - 1 - pixel : pixel])], blend, blendLevel);
            }
        }
    }
}
