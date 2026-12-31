// SPDX-License-Identifier: BSD-3-Clause
// Managed adaptation of src/renderer.cpp. Copyright David Haywood, Ryan Holtz.
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace GeneralPlus.Core.Peripherals.Video;

public sealed partial class VideoRenderer
{
    private static readonly byte[] BlendLevels = [8, 16, 24, 32];

    /// <summary>
    /// Draws one scanline of an enabled page into the line buffer, handling bitmap line
    /// mode, compression, rotation and row scroll.
    /// </summary>
    /// <param name="clip">Visible area; bounds the bitmap line mode.</param>
    /// <param name="scanline">Screen line being drawn.</param>
    /// <param name="graphicsHigh">
    /// High graphics segment register: address bits 16 and up in free-size mode;
    /// bit 15 offsets tile colors by 0x200 palette entries.
    /// </param>
    /// <param name="graphicsLow">Low graphics segment register, in 64-word units outside free-size mode.</param>
    /// <param name="scroll">Horizontal and vertical scroll registers of the page.</param>
    /// <param name="map">Page attribute, control, tile map pointer and extra attribute map pointer registers.</param>
    /// <param name="palette">Palette RAM of RGB555 colors.</param>
    /// <param name="rowScroll">Per-line horizontal scroll table used when the page enables row scroll.</param>
    /// <param name="high">Optional high words for this page’s tile and attribute map pointers.</param>
    /// <param name="attributeHigh">High attribute register; bit 0 selects the page sizes of 2048 pixels and wider.</param>
    /// <param name="horizontalScale">Per-line horizontal compression table, for the page that has it.</param>
    /// <param name="rotation">Cosine and sine registers, for the pages that turn and zoom.</param>
    private void DrawPage(
        ClipRectangle clip,
        uint scanline,
        ushort graphicsHigh,
        ushort graphicsLow,
        ReadOnlySpan<ushort> scroll,
        ReadOnlySpan<ushort> map,
        ReadOnlySpan<ushort> palette,
        ReadOnlySpan<ushort> rowScroll,
        ReadOnlySpan<ushort> high = default,
        ushort attributeHigh = 0,
        ReadOnlySpan<ushort> horizontalScale = default,
        ReadOnlySpan<ushort> rotation = default)
    {
        uint attributes = map[0];
        uint control = map[1];
        uint tileMap = map[2];
        uint extraMap = map[3];
        if (!high.IsEmpty)
        {
            tileMap |= (uint)high[0] << 16;
            extraMap |= (uint)high[1] << 16;
        }
        uint graphics = (_videoControl & 0x40) != 0
            ? ((uint)(graphicsHigh & 0x7ff) << 16) | graphicsLow
            : (uint)graphicsLow * 64;
        ReadOnlySpan<ushort> pagePalette = palette[TextPalette(graphicsHigh)..];
        uint logicalLine = scanline;
        if ((control & 0x40) != 0)
        {
            logicalLine = _verticalLines[scanline];
            if (logicalLine == uint.MaxValue)
            {
                return;
            }
        }
        if ((control & 1) != 0)
        {
            DrawBitmapLine(clip, scanline, logicalLine, graphics, scroll, map, pagePalette, rowScroll, horizontalScale,
                tileMap, extraMap, attributeHigh, rotation);
            return;
        }

        int pageSize = PageSize(attributes, attributeHigh);
        int totalWidth = PageWidth(pageSize);
        uint yMask = (uint)PageHeight(pageSize) - 1;
        int screenWidth = clip.MaxX + 1;
        // Pages of 2048 pixels and wider count their tile sizes from 32 instead of 8.
        int smallestTile = pageSize < 4 ? 0 : 2;
        int widthShift = smallestTile + (int)((attributes & 0x30) >> 4);
        int tileHeight = 8 << (smallestTile + (int)((attributes & 0xc0) >> 6));
        int tileWidth = 8 << widthShift;
        int tilesPerRow = totalWidth / tileWidth;
        uint bitmapY = (logicalLine + scroll[1]) & yMask;
        uint tileY = bitmapY / (uint)tileHeight;
        uint tileLine = bitmapY % (uint)tileHeight;
        int bitsPerPixel = ((int)(attributes & 3) + 1) << 1;
        int wordsPerRow = bitsPerPixel * tileWidth / 16;
        // Text control bit 9 selects 64-level blending at the level in bits
        // 10-15; otherwise the 4-level register 0x702a applies.
        byte blendLevel = (control & 0x200) != 0
            ? (byte)(control >> 10 >> 1)
            : BlendLevels[_blendControl & 3];
        int wordsPerTile = (_videoControl & 4) != 0 ? 8 : wordsPerRow * tileHeight;
        int realScroll = scroll[0];
        if ((control & 0x10) != 0)
        {
            // One entry per screen line: firmware fills only 240 of them for a page whose
            // vertical compression shows 480 map lines.
            realScroll += (short)rowScroll[LineEntry(scanline)];
        }

        if ((control & 0x20) != 0 && !horizontalScale.IsEmpty)
        {
            DrawCompressedLine(screenWidth, horizontalScale[LineEntry(scanline)], scroll[0],
                realScroll - scroll[0], totalWidth, tileWidth, tileHeight, tileY, tileLine, tileMap, extraMap, attributes, control, graphics,
                bitsPerPixel, wordsPerRow, wordsPerTile, pagePalette, blendLevel);
            return;
        }

        if ((control & 0x20) != 0 && !rotation.IsEmpty)
        {
            DrawRotatedLine(screenWidth, scanline, scroll, RotationStep(rotation[0]), RotationStep(rotation[1]),
                totalWidth, yMask, tileWidth, tileHeight, tileMap, extraMap, attributes, control, graphics,
                bitsPerPixel, wordsPerRow, wordsPerTile, pagePalette, blendLevel);
            return;
        }

        int upperScroll = realScroll >> (widthShift + 3);
        int fineScroll = realScroll & (tileWidth - 1);
        int end = (screenWidth + fineScroll + tileWidth - 1) / tileWidth;
        for (int x = 0; x < end; x++)
        {
            int mapX = (x + upperScroll) & (tilesPerRow - 1);
            uint tileAddress = (uint)mapX + ((uint)tilesPerRow * tileY);
            uint tile = (control & 4) != 0 ? ReadMemory(tileMap) : ReadMemory(tileMap + tileAddress);
            if (tile == 0 && (_videoControl & 2) != 0)
            {
                continue;
            }

            ReadTileAttributes(extraMap, tileAddress, bitsPerPixel, attributes, control, ref tile,
                out uint tileAttributes, out uint tileControl, out uint paletteOffset);
            int drawX = (x * tileWidth) - fineScroll;
            // The map column wraps above; screen columns do not.
            uint row = (tileAttributes & 8) != 0 ? (uint)tileHeight - 1 - tileLine : tileLine;
            uint address = unchecked(graphics + ((uint)wordsPerTile * tile) + ((uint)wordsPerRow * row));
            ReadOnlySpan<ushort> colors = pagePalette.Slice((int)paletteOffset, 1 << bitsPerPixel);
            DrawTileRow(screenWidth, -1, tileWidth, address, drawX, bitsPerPixel, colors,
                (tileAttributes & 4) != 0, (tileControl & 0x100) != 0, blendLevel);
        }
    }

    /// <summary>
    /// A tile's own attributes: its map entry's number extended, or its flips, colour
    /// and blending, from the extra attribute map where the page uses it.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ReadTileAttributes(uint extraMap, uint tileAddress, int bitsPerPixel, uint attributes, uint control,
        ref uint tile, out uint tileAttributes, out uint tileControl, out uint paletteOffset)
    {
        tileAttributes = attributes;
        tileControl = control;
        if ((_videoControl & 4) != 0 || (control & 2) == 0)
        {
            if ((control & 4) != 0)
            {
                // Wallpaper repeats the first tile with the first tile's attributes.
                tileAddress = 0;
            }
            ushort extra = ReadMemory(extraMap + (tileAddress / 2));
            // A map row holds an even number of tiles, so the address has the column's parity.
            if ((tileAddress & 1) != 0)
            {
                extra >>= 8;
            }
            else
            {
                extra &= 255;
            }

            if ((_videoControl & 4) != 0)
            {
                tile |= (uint)(extra & 255) << 16;
            }
            else
            {
                tileAttributes &= ~0x000cu;
                tileAttributes |= (uint)((extra >> 2) & 0x0c);
                tileAttributes &= ~0x0f00u;
                tileAttributes |= (uint)((extra << 8) & 0x0f00);
                tileControl &= ~0x0100u;
                tileControl |= (uint)((extra << 2) & 0x0100);
            }
        }

        paletteOffset = (tileAttributes & 0x0f00) >> 4;
        paletteOffset = (paletteOffset >> bitsPerPixel) << bitsPerPixel;
    }

    // Page size code 0-7: attribute bits 14-15 and, on chips that have the
    // register, bit 0 of the high attribute word.
    private static int PageSize(uint attributes, ushort attributeHigh)
    {
        return (int)((attributes >> 14) & 3) | ((attributeHigh & 1) << 2);
    }

    // 512, 512, 1024, 1024, 2048, 2048, 4096, 4096 pixels.
    private static int PageWidth(int pageSize) => 512 << (pageSize >> 1);

    // 256, 512, 512, 1024, 1024, 2048, 2048, 4096 pixels.
    private static int PageHeight(int pageSize) => 256 << ((pageSize + 1) >> 1);

    // First entry of the 256-color palette selected by a layer's segment register.
    private int TextPalette(ushort graphicsHigh)
    {
        int palette = (graphicsHigh & 0x8000) != 0 ? 0x200 : 0;
        return _paletteSelection && (graphicsHigh & 0x4000) != 0 ? palette | 0x100 : palette;
    }

    // Page control bit 3 enables a page; its attribute bits 12-13 are its priority.
    private static int PagePriority(ushort attributes, ushort control)
    {
        return (control & 8) == 0 ? -1 : (attributes >> 12) & 3;
    }

    /// <summary>Draws one row of a tile or an unscaled sprite.</summary>
    /// <param name="screenWidth">Visible columns.</param>
    /// <param name="wrapMask">Mask that wraps columns around the coordinate space; -1 for none.</param>
    /// <param name="tileWidth">Pixels in the row.</param>
    /// <param name="address">First word of the row.</param>
    /// <param name="drawX">Column of the tile's left edge.</param>
    /// <param name="bitsPerPixel">2, 4, 6 or 8.</param>
    /// <param name="colors">The palette entries its pixels select from, one for each value.</param>
    /// <param name="flipX">Whether the row is drawn right to left.</param>
    /// <param name="blend">Whether opaque pixels mix with the line.</param>
    /// <param name="blendLevel">Opacity in 32nds.</param>
    private void DrawTileRow(int screenWidth, int wrapMask, int tileWidth, uint address, int drawX, int bitsPerPixel,
        ReadOnlySpan<ushort> colors, bool flipX, bool blend, byte blendLevel)
    {
        int left = drawX & wrapMask;
        if (left < 0 || left + tileWidth > screenWidth || bitsPerPixel == 2)
        {
            DrawPartialTileRow(screenWidth, wrapMask, tileWidth, address, drawX, bitsPerPixel, colors, flipX, blend,
                blendLevel);
            return;
        }
        Span<ushort> pixels = _line.AsSpan(left, tileWidth);
        if (bitsPerPixel == 4)
        {
            DrawTileRow4(pixels, address, colors, flipX, blend, blendLevel);
        }
        else if (bitsPerPixel == 6)
        {
            DrawTileRow6(pixels, address, colors, flipX, blend, blendLevel);
        }
        else
        {
            DrawTileRow8(pixels, address, colors, flipX, blend, blendLevel);
        }
    }

    /// <summary>One row of a 16-colour tile that lies wholly on the screen: four pixels a word, the low byte's first.</summary>
    /// <param name="pixels">The tile's columns of the line buffer.</param>
    /// <param name="address">First word of the row.</param>
    /// <param name="colors">The tile's 16 palette entries.</param>
    /// <param name="flipX">Whether the row is drawn right to left.</param>
    /// <param name="blend">Whether opaque pixels mix with the line.</param>
    /// <param name="blendLevel">Opacity in 32nds.</param>
    private void DrawTileRow4(Span<ushort> pixels, uint address, ReadOnlySpan<ushort> colors, bool flipX, bool blend,
        byte blendLevel)
    {
        bool skipEmpty = (colors[0] & 0x8000) != 0;
        int step = flipX ? -1 : 1;
        ref ushort first = ref MemoryMarshal.GetReference(pixels);
        // The palette has an entry for each of the 16 values, and the row's
        // words cover exactly the tile's width: neither needs a bounds check.
        ref ushort palette = ref MemoryMarshal.GetReference(colors);
        nint x = flipX ? pixels.Length - 1 : 0;
        for (int count = pixels.Length; count > 0; count -= 4, x += 4 * step)
        {
            uint word = ReadMemory(address++ & MemoryAddressMask);
            if (word == 0 && skipEmpty)
            {
                continue;
            }
            Plot(ref Unsafe.Add(ref first, x), Unsafe.Add(ref palette, (nint)((word >> 4) & 15)), blend, blendLevel);
            Plot(ref Unsafe.Add(ref first, x + step), Unsafe.Add(ref palette, (nint)(word & 15)), blend, blendLevel);
            Plot(ref Unsafe.Add(ref first, x + (2 * step)), Unsafe.Add(ref palette, (nint)(word >> 12)), blend, blendLevel);
            Plot(ref Unsafe.Add(ref first, x + (3 * step)), Unsafe.Add(ref palette, (nint)((word >> 8) & 15)), blend, blendLevel);
        }
    }

    // Three words hold eight pixels, from the high bits of each byte on and the low byte first.
    private void DrawTileRow6(Span<ushort> pixels, uint address, ReadOnlySpan<ushort> colors, bool flipX, bool blend,
        byte blendLevel)
    {
        bool skipEmpty = (colors[0] & 0x8000) != 0;
        int step = flipX ? -1 : 1;
        ref ushort first = ref MemoryMarshal.GetReference(pixels);
        ref ushort palette = ref MemoryMarshal.GetReference(colors);
        nint x = flipX ? pixels.Length - 1 : 0;
        for (int count = pixels.Length; count > 0; count -= 8, x += 8 * step)
        {
            uint word0 = ReadMemory(address++ & MemoryAddressMask);
            uint word1 = ReadMemory(address++ & MemoryAddressMask);
            uint word2 = ReadMemory(address++ & MemoryAddressMask);
            if ((word0 | word1 | word2) == 0 && skipEmpty)
            {
                continue;
            }
            uint left = ((word0 & 0xff) << 16) | (word0 & 0xff00) | (word1 & 0xff);
            uint right = ((word1 & 0xff00) << 8) | ((word2 & 0xff) << 8) | (word2 >> 8);
            Plot(ref Unsafe.Add(ref first, x), Unsafe.Add(ref palette, (nint)(left >> 18)), blend, blendLevel);
            Plot(ref Unsafe.Add(ref first, x + step), Unsafe.Add(ref palette, (nint)((left >> 12) & 63)), blend, blendLevel);
            Plot(ref Unsafe.Add(ref first, x + (2 * step)), Unsafe.Add(ref palette, (nint)((left >> 6) & 63)), blend, blendLevel);
            Plot(ref Unsafe.Add(ref first, x + (3 * step)), Unsafe.Add(ref palette, (nint)(left & 63)), blend, blendLevel);
            Plot(ref Unsafe.Add(ref first, x + (4 * step)), Unsafe.Add(ref palette, (nint)(right >> 18)), blend, blendLevel);
            Plot(ref Unsafe.Add(ref first, x + (5 * step)), Unsafe.Add(ref palette, (nint)((right >> 12) & 63)), blend, blendLevel);
            Plot(ref Unsafe.Add(ref first, x + (6 * step)), Unsafe.Add(ref palette, (nint)((right >> 6) & 63)), blend, blendLevel);
            Plot(ref Unsafe.Add(ref first, x + (7 * step)), Unsafe.Add(ref palette, (nint)(right & 63)), blend, blendLevel);
        }
    }

    /// <summary>As <see cref="DrawTileRow4"/> for a 256-colour tile: two pixels a word, the low byte's first.</summary>
    private void DrawTileRow8(Span<ushort> pixels, uint address, ReadOnlySpan<ushort> colors, bool flipX, bool blend,
        byte blendLevel)
    {
        bool skipEmpty = (colors[0] & 0x8000) != 0;
        int step = flipX ? -1 : 1;
        ref ushort first = ref MemoryMarshal.GetReference(pixels);
        ref ushort palette = ref MemoryMarshal.GetReference(colors);
        nint x = flipX ? pixels.Length - 1 : 0;
        for (int count = pixels.Length; count > 0; count -= 2, x += 2 * step)
        {
            uint word = ReadMemory(address++ & MemoryAddressMask);
            if (word == 0 && skipEmpty)
            {
                continue;
            }
            Plot(ref Unsafe.Add(ref first, x), Unsafe.Add(ref palette, (nint)(word & 255)), blend, blendLevel);
            Plot(ref Unsafe.Add(ref first, x + step), Unsafe.Add(ref palette, (nint)(word >> 8)), blend, blendLevel);
        }
    }

    /// <summary>As <see cref="DrawTileRow"/>, pixel by pixel: any depth, and rows partly off the screen.</summary>
    private void DrawPartialTileRow(int screenWidth, int wrapMask, int tileWidth, uint address, int drawX,
        int bitsPerPixel, ReadOnlySpan<ushort> colors, bool flipX, bool blend, byte blendLevel)
    {
        uint bits = 0;
        int availableBits = 0;
        int x = flipX ? tileWidth - 1 : 0;
        while (flipX ? x >= 0 : x < tileWidth)
        {
            int destination = (drawX + x) & wrapMask;
            bits <<= bitsPerPixel;
            if (availableBits < bitsPerPixel)
            {
                ushort value = ReadMemory(address++ & MemoryAddressMask);
                value = (ushort)((value << 8) | (value >> 8));
                bits |= (uint)value << (bitsPerPixel - availableBits);
                availableBits += 16;
            }

            availableBits -= bitsPerPixel;
            uint colorIndex = bits >> 16;
            bits &= 0xffff;
            if ((uint)destination < (uint)screenWidth)
            {
                Plot(destination, colors[(int)colorIndex], blend, blendLevel);
            }

            x += flipX ? -1 : 1;
        }
    }

    /// <summary>Write an opaque color to the line, blended with what is there when asked; bit 15 marks transparency.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Plot(int destination, ushort color, bool blend, byte blendLevel)
    {
        Plot(ref _line[destination], color, blend, blendLevel);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Plot(ref ushort pixel, ushort color, bool blend, byte blendLevel)
    {
        if ((color & 0x8000) != 0)
        {
            return;
        }
        if (blend)
        {
            // The line never holds a transparent colour.
            ushort bottom = pixel;
            pixel = (ushort)(
                (Mix((bottom >> 10) & 31, (color >> 10) & 31, blendLevel) << 10)
                | (Mix((bottom >> 5) & 31, (color >> 5) & 31, blendLevel) << 5)
                | Mix(bottom & 31, color & 31, blendLevel));
        }
        else
        {
            pixel = color;
        }
    }

    /// <summary>Decode one source row of a tile into palette indices, left to right as stored.</summary>
    private void DecodeTileRow(uint graphics, uint tile, uint tileLine, bool flipY,
        int tileHeight, int tileWidth, int bitsPerPixel, int wordsPerRow, int wordsPerTile, Span<ushort> row)
    {
        uint yMask = flipY ? (uint)(tileHeight - 1) : 0;
        uint address = unchecked(graphics + ((uint)wordsPerTile * tile) + ((uint)wordsPerRow * (tileLine ^ yMask)));
        uint bits = 0;
        int availableBits = 0;
        for (int x = 0; x < tileWidth; x++)
        {
            bits <<= bitsPerPixel;
            if (availableBits < bitsPerPixel)
            {
                ushort value = ReadMemory(address++ & MemoryAddressMask);
                value = (ushort)((value << 8) | (value >> 8));
                bits |= (uint)value << (bitsPerPixel - availableBits);
                availableBits += 16;
            }
            availableBits -= bitsPerPixel;
            row[x] = (ushort)(bits >> 16);
            bits &= 0xffff;
        }
    }

    /// <summary>
    /// One scanline of a bitmap page (text control bit 0), following the GPL951xx PPU driver.
    /// Each map line has its own start address: number array entry n holds its low word and
    /// byte n of the attribute array its high byte (even lines in the low byte), offsets from
    /// the page's segment. A page whose attribute sets both horizontal size bits (4-5) and that takes
    /// its attributes from the registers (control bit 1) instead has the PPU compute line n at n times
    /// a line of 320, 640, 512 or 1024 pixels, chosen by the vertical size bits (6-7); the driver uses
    /// that "special" mode for those widths. Firmware that sets the size bits with control bit 1 clear
    /// supplies a line table.
    /// The page size (attribute bits 14-15) gives 256, 512, 512 or 1024 map lines and 512 or
    /// 1024 columns, which the vertical and horizontal scroll and line movement wrap within.
    /// Vertical compression chooses the map line as it does for tiles.
    /// Pixels use the palette depth (2, 4, 6 or 8 bits, bytes swapped as in tiles) or, with
    /// control bit 7, 16 bits: RGB555 with bit 15 transparent, or RGB565 when the attribute's
    /// colour field is 1, reduced to RGB555 for the line buffer. Blending follows the page
    /// control as for tiles.
    /// </summary>
    private void DrawBitmapLine(
        ClipRectangle clip,
        uint scanline,
        uint logicalLine,
        uint graphics,
        ReadOnlySpan<ushort> scroll,
        ReadOnlySpan<ushort> map,
        ReadOnlySpan<ushort> palette,
        ReadOnlySpan<ushort> rowScroll,
        ReadOnlySpan<ushort> horizontalScale,
        uint tileMap,
        uint extraMap,
        ushort attributeHigh,
        ReadOnlySpan<ushort> rotation)
    {
        uint attributes = map[0];
        uint control = map[1];
        int pageSize = PageSize(attributes, attributeHigh);
        uint lines = (uint)PageHeight(pageSize);
        int columns = PageWidth(pageSize);
        // With no turn the whole line has the same source row. Position and
        // offset then act as the two ends of the zoom, even at unit scale.
        bool zoom = (control & 0x20) != 0 && !rotation.IsEmpty && RotationStep(rotation[1]) == 0;
        int step = zoom ? RotationStep(rotation[0]) : 1 << RotationShift;
        uint mapLine = zoom
            ? (uint)((((int)logicalLine - scroll[3]) * step) >> RotationShift) + scroll[1]
            : logicalLine + scroll[1];
        mapLine = (control & 4) != 0 ? 0 : mapLine & (lines - 1);
        bool color16 = (control & 0x80) != 0;
        int bitsPerPixel = color16 ? 16 : ((int)(attributes & 3) + 1) << 1;
        uint address;
        if ((attributes & 0x30) == 0x30 && (control & 2) != 0)
        {
            columns = ((attributes >> 6) & 3) switch
            {
                0 => 320,
                1 => 640,
                2 => 512,
                _ => 1024,
            };
            address = unchecked(graphics + (mapLine * (uint)columns * (uint)bitsPerPixel / 16));
        }
        else
        {
            uint low = ReadMemory(tileMap + mapLine);
            ushort high = ReadMemory(extraMap + (mapLine / 2));
            high = (mapLine & 1) != 0 ? (ushort)(high >> 8) : (ushort)(high & 255);
            address = unchecked((low | ((uint)high << 16)) + graphics);
        }

        int horizontal = scroll[0] - (zoom ? scroll[2] : 0);
        if ((control & 0x10) != 0)
        {
            horizontal += (short)rowScroll[LineEntry(scanline)];
        }
        bool blend = (control & 0x100) != 0;
        byte blendLevel = (control & 0x200) != 0
            ? (byte)(control >> 10 >> 1)
            : BlendLevels[_blendControl & 3];
        uint paletteOffset = (attributes & 0x0f00) >> 4;
        paletteOffset = (paletteOffset >> bitsPerPixel) << bitsPerPixel;
        bool rgb565 = color16 && (attributes & 3) == 1;
        uint mask = bitsPerPixel == 16 ? 0xffffu : (1u << bitsPerPixel) - 1;

        if ((control & 0x20) != 0 && !horizontalScale.IsEmpty)
        {
            DrawCompressedBitmapLine(clip, horizontalScale[LineEntry(scanline)], scroll[0],
                horizontal - scroll[0], columns, address,
                bitsPerPixel, rgb565, color16 ? default : palette[(int)paletteOffset..], blend, blendLevel);
            return;
        }

        if (step != (1 << RotationShift))
        {
            int position = ((horizontal + scroll[2]) << RotationShift) + ((clip.MinX - scroll[2]) * step);
            for (int x = clip.MinX; x <= clip.MaxX; x++, position += step)
            {
                int source = (position >> RotationShift) % columns;
                uint bit = (uint)((source < 0 ? source + columns : source) * bitsPerPixel);
                uint data = BitmapBits(address + (bit / 16), bitsPerPixel);
                uint pixel = (data >> (int)(32 - bitsPerPixel - (bit & 15))) & mask;
                Plot(x, BitmapColor(pixel, rgb565, color16 ? default : palette[(int)paletteOffset..]), blend, blendLevel);
            }
            return;
        }

        // Read the line as a bit stream from the first visible column, restarting at
        // column 0 when the scroll wraps past the line's end.
        int column = (((clip.MinX + horizontal) % columns) + columns) % columns;
        uint bitPosition = (uint)column * (uint)bitsPerPixel;
        uint word = address + (bitPosition / 16);
        uint bits = 0;
        int available = 0;
        int skip = (int)(bitPosition & 15);
        for (int x = clip.MinX; x <= clip.MaxX; x++)
        {
            while (available < bitsPerPixel)
            {
                ushort value = ReadMemory(word++ & MemoryAddressMask);
                if (!color16)
                {
                    value = (ushort)((value << 8) | (value >> 8));
                }
                bits = (bits << 16) | value;
                available += 16 - skip;
                bits &= available >= 32 ? uint.MaxValue : (1u << available) - 1;
                skip = 0;
            }
            available -= bitsPerPixel;
            uint pixel = (bits >> available) & mask;
            bits &= available == 0 ? 0 : (1u << available) - 1;
            ushort color;
            if (!color16)
            {
                color = palette[(int)(paletteOffset + pixel)];
            }
            else if (rgb565)
            {
                color = (ushort)(((pixel >> 1) & 0x7fe0) | (pixel & 31));
            }
            else
            {
                color = (ushort)pixel;
            }
            Plot(x, color, blend, blendLevel);

            if (++column == columns)
            {
                column = 0;
                word = address;
                bits = 0;
                available = 0;
            }
        }
    }
}
