// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace GeneralPlus.Core.Peripherals.Video;

// Horizontal compression.
public sealed partial class VideoRenderer
{
    // The scale at which a line keeps its width; 0x40 halves it and larger values widen it.
    private const int FullScale = 0x80;

    // The table's entries have nine bits.
    private const int ScaleMask = 0x1ff;

    // The column that stays in place, the middle of a 320-pixel line. VGA scales in the same
    // coordinates, each two pixels wide: firmware scrolls a 1024-pixel road by 512 - 160 to centre it,
    // and sets scales at which the road reaches the objects beside it only then.
    private const int ScaleCentre = 160;

    private int LineEntry(uint scanline) => (int)((scanline >> _lineEntryShift) & 255);

    // Tiles of the widest pages are up to 256 pixels wide.
    private const int LargestTile = 256;

    /// <summary>
    /// Draws a line of a horizontally compressed bitmap page, scaled like the lines of tile pages.
    /// </summary>
    private void DrawCompressedBitmapLine(ClipRectangle clip, ushort scale, int scroll, int movement, int columns, uint address,
        int bitsPerPixel, bool rgb565, ReadOnlySpan<ushort> palette, bool blend, byte blendLevel)
    {
        int divisor = scale & ScaleMask;
        if (divisor == 0)
        {
            return;
        }
        if (bitsPerPixel == 8 && TryGetWords(address, columns / 2, out ReadOnlySpan<ushort> words))
        {
            DrawCompressedBytes(_line.AsSpan(clip.MinX, clip.MaxX - clip.MinX + 1), MemoryMarshal.AsBytes(words),
                new CompressedColumns(clip.MinX, scroll, movement, divisor, _lineEntryShift, columns), palette[..256], blend, blendLevel);
            return;
        }
        uint mask = (1u << bitsPerPixel) - 1;
        uint loaded = uint.MaxValue;
        uint bits = 0;
        int shown = -1;
        ushort color = 0;
        var source = new CompressedColumns(clip.MinX, scroll, movement, divisor, _lineEntryShift, columns);
        for (int x = clip.MinX; x <= clip.MaxX; x++)
        {
            int column = source.Next();
            // Widened lines and the edges beside the page show a column several times.
            if (column != shown)
            {
                shown = column;
                uint position = (uint)(column * bitsPerPixel);
                uint word = position / 16;
                if (word != loaded)
                {
                    loaded = word;
                    bits = BitmapBits(address + word, bitsPerPixel);
                }
                uint pixel = (bits >> (int)(32 - bitsPerPixel - (position & 15))) & mask;
                color = BitmapColor(pixel, rgb565, palette);
            }
            Plot(x, color, blend, blendLevel);
        }
    }

    // The first pixel is in the low byte, so on a little-endian host a page's bytes are its columns.
    private static void DrawCompressedBytes(Span<ushort> pixels, ReadOnlySpan<byte> page, CompressedColumns source,
        ReadOnlySpan<ushort> palette, bool blend, byte blendLevel)
    {
        // The columns stay within the page, and the palette has an entry for every byte: neither needs a bounds check.
        ref byte columns = ref MemoryMarshal.GetReference(page);
        ref ushort colors = ref MemoryMarshal.GetReference(palette);
        for (int x = 0; x < pixels.Length; x++)
        {
            nint pixel = Unsafe.Add(ref columns, (nint)source.Next());
            Plot(ref pixels[x], Unsafe.Add(ref colors, pixel), blend, blendLevel);
        }
    }

    private uint BitmapBits(uint address, int bitsPerPixel)
    {
        uint bits = (uint)ReadBitmapWord(address, bitsPerPixel) << 16;
        // Six-bit pixels can cross into the next word.
        return bitsPerPixel == 6 ? bits | ReadBitmapWord(address + 1, bitsPerPixel) : bits;
    }

    // The first pixel is in the low byte, except of direct colours, which fill the word.
    private ushort ReadBitmapWord(uint address, int bitsPerPixel)
    {
        ushort value = ReadMemory(address & MemoryAddressMask);
        return bitsPerPixel == 16 ? value : (ushort)((value << 8) | (value >> 8));
    }

    private static ushort BitmapColor(uint pixel, bool rgb565, ReadOnlySpan<ushort> palette)
    {
        if (!palette.IsEmpty)
        {
            return palette[(int)pixel];
        }
        return rgb565 ? (ushort)(((pixel >> 1) & 0x7fe0) | (pixel & 31)) : (ushort)pixel;
    }

    /// <summary>
    /// Draws a line of a horizontally compressed tile page (text control bit 5): the line
    /// is <paramref name="scale"/> / 128 of its width. Line movement shifts the
    /// line before it is scaled about its middle.
    /// </summary>
    /// <remarks>
    /// The scale is documented in the SPG290 programming guide, whose picture of a road
    /// narrowing line by line keeps its middle at column 160 and does not repeat the page beside it.
    /// Firmware draws a road that fades to one flat colour at both edges of its page, for the
    /// edges to continue to the sides of the screen. That line movement comes before
    /// scaling follows from firmware that shows a 480-pixel map from its first column at half
    /// width with a movement of 80: 160 + (80 - 160) * 2 = 0. Which source pixel a screen
    /// pixel takes between whole steps is assumed.
    /// </remarks>
    private void DrawCompressedLine(int screenWidth, ushort scale, int scroll, int movement, int totalWidth,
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
        var source = new CompressedColumns(0, scroll, movement, divisor, _lineEntryShift, totalWidth);
        for (int x = 0; x < screenWidth; x++)
        {
            int column = source.Next();
            int mapX = column / tileWidth;
            if (mapX != decoded)
            {
                decoded = mapX;
                uint tileAddress = (uint)mapX + ((uint)tilesPerRow * tileY);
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
