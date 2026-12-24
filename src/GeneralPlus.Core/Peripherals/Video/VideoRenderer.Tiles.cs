// SPDX-License-Identifier: BSD-3-Clause
// Managed adaptation of src/renderer.cpp. Copyright David Haywood, Ryan Holtz.
using System.Runtime.CompilerServices;

namespace GeneralPlus.Core.Peripherals.Video;

public sealed partial class VideoRenderer
{
    private static readonly byte[] BlendLevels = [8, 16, 24, 32];

    /// <summary>
    /// Draws one scanline of a tile page into the line buffer if the page is enabled
    /// and has the given priority, handling bitmap line mode, compression and row scroll.
    /// </summary>
    /// <param name="clip">Visible area; bounds the bitmap line mode.</param>
    /// <param name="scanline">Screen line being drawn.</param>
    /// <param name="priority">Priority level, 0 to 3, the page must have to be drawn.</param>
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
        int priority,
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
        if ((control & 8) == 0 || ((attributes & 0x3000) >> 12) != priority)
        {
            return;
        }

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
        if ((control & 1) != 0)
        {
            DrawBitmapLine(clip, scanline, graphics, scroll, map, pagePalette, rowScroll, tileMap, extraMap,
                attributeHigh);
            return;
        }

        uint logicalLine = scanline;
        if ((control & 0x40) != 0)
        {
            logicalLine = _verticalLines[scanline];
            if (logicalLine == uint.MaxValue)
            {
                return;
            }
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
            ? (byte)((control >> 10) >> 1)
            : BlendLevels[_blendControl & 3];
        int wordsPerTile = (_videoControl & 4) != 0 ? 8 : wordsPerRow * tileHeight;
        int realScroll = scroll[0];
        if ((control & 0x10) != 0)
        {
            // One entry per screen line: firmware fills only 240 of them for a page whose
            // vertical compression shows 480 map lines.
            realScroll += (short)rowScroll[(int)(scanline & 255)];
        }

        if ((control & 0x20) != 0 && !horizontalScale.IsEmpty)
        {
            DrawCompressedLine(screenWidth, horizontalScale[(int)(scanline & 255)], realScroll, totalWidth,
                tileWidth, tileHeight, tileY, tileLine, tileMap, extraMap, attributes, control, graphics,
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
            uint tileAddress = (uint)mapX + (uint)tilesPerRow * tileY;
            uint tile = (control & 4) != 0 ? ReadMemory(tileMap) : ReadMemory(tileMap + tileAddress);
            if (tile == 0 && (_videoControl & 2) != 0)
            {
                continue;
            }

            ReadTileAttributes(extraMap, tileAddress, bitsPerPixel, attributes, control, ref tile,
                out uint tileAttributes, out uint tileControl, out uint paletteOffset);
            int drawX = x * tileWidth - fineScroll;
            // The map column wraps above; screen columns do not.
            DrawTileStrip(screenWidth, -1,
                (tileControl & 0x100) != 0, (tileAttributes & 4) != 0,
                tileHeight, tileWidth, graphics, tile, tileLine, drawX, (tileAttributes & 8) != 0,
                paletteOffset, bitsPerPixel, wordsPerRow, wordsPerTile, pagePalette, blendLevel);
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
            ushort extra = (control & 4) != 0
                ? ReadMemory(extraMap)
                : ReadMemory(extraMap + tileAddress / 2);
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

    private void DrawTileStrip(
        int screenWidth,
        int drawMask,
        bool blend,
        bool flipX,
        int tileHeight,
        int tileWidth,
        uint graphics,
        uint tile,
        uint tileLine,
        int drawX,
        bool flipY,
        uint paletteOffset,
        int bitsPerPixel,
        int wordsPerRow,
        int wordsPerTile,
        ReadOnlySpan<ushort> palette,
        byte blendLevel)
    {
        uint yMask = flipY ? (uint)(tileHeight - 1) : 0;
        uint address = unchecked(graphics + (uint)wordsPerTile * tile + (uint)wordsPerRow * (tileLine ^ yMask));
        uint bits = 0;
        int availableBits = 0;
        int x = flipX ? tileWidth - 1 : 0;
        while (flipX ? x >= 0 : x < tileWidth)
        {
            int destination = (drawX + x) & drawMask;
            bits <<= bitsPerPixel;
            if (availableBits < bitsPerPixel)
            {
                ushort value = ReadMemory(address++ & MemoryAddressMask);
                value = (ushort)((value << 8) | (value >> 8));
                bits |= (uint)value << (bitsPerPixel - availableBits);
                availableBits += 16;
            }

            availableBits -= bitsPerPixel;
            uint colorIndex = paletteOffset + (bits >> 16);
            bits &= 0xffff;
            if ((uint)destination < (uint)screenWidth)
            {
                Plot(destination, palette[(int)colorIndex], blend, blendLevel);
            }

            x += flipX ? -1 : 1;
        }
    }

    /// <summary>Write an opaque color to the line, blended with what is there when asked; bit 15 marks transparency.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Plot(int destination, ushort color, bool blend, byte blendLevel)
    {
        if ((color & 0x8000) != 0)
        {
            return;
        }
        if (blend && (_line[destination] & 0x8000) == 0)
        {
            ushort bottom = _line[destination];
            _line[destination] = (ushort)(
                (Mix((bottom >> 10) & 31, (color >> 10) & 31, blendLevel) << 10)
                | (Mix((bottom >> 5) & 31, (color >> 5) & 31, blendLevel) << 5)
                | Mix(bottom & 31, color & 31, blendLevel));
        }
        else
        {
            _line[destination] = color;
        }
    }

    /// <summary>Decode one source row of a tile into palette indices, left to right as stored.</summary>
    private void DecodeTileRow(uint graphics, uint tile, uint tileLine, bool flipY,
        int tileHeight, int tileWidth, int bitsPerPixel, int wordsPerRow, int wordsPerTile, Span<ushort> row)
    {
        uint yMask = flipY ? (uint)(tileHeight - 1) : 0;
        uint address = unchecked(graphics + (uint)wordsPerTile * tile + (uint)wordsPerRow * (tileLine ^ yMask));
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
    /// the page's segment. A page whose attribute sets both horizontal size bits (4-5) instead
    /// has the PPU compute line n at n times a line of 320, 640, 512 or 1024 pixels, chosen
    /// by the vertical size bits (6-7); the driver uses that "special" mode for those widths.
    /// The page size (attribute bits 14-15) gives 256, 512, 512 or 1024 map lines and 512 or
    /// 1024 columns, which the vertical and horizontal scroll and line movement wrap within.
    /// Pixels use the palette depth (2, 4, 6 or 8 bits, bytes swapped as in tiles) or, with
    /// control bit 7, 16 bits: RGB555 with bit 15 transparent, or RGB565 when the attribute's
    /// colour field is 1, reduced to RGB555 for the line buffer. Blending follows the page
    /// control as for tiles.
    /// </summary>
    private void DrawBitmapLine(
        ClipRectangle clip,
        uint scanline,
        uint graphics,
        ReadOnlySpan<ushort> scroll,
        ReadOnlySpan<ushort> map,
        ReadOnlySpan<ushort> palette,
        ReadOnlySpan<ushort> rowScroll,
        uint tileMap,
        uint extraMap,
        ushort attributeHigh)
    {
        uint attributes = map[0];
        uint control = map[1];
        int pageSize = PageSize(attributes, attributeHigh);
        uint lines = (uint)PageHeight(pageSize);
        int columns = PageWidth(pageSize);
        uint mapLine = (scanline + scroll[1]) & (lines - 1);
        bool color16 = (control & 0x80) != 0;
        int bitsPerPixel = color16 ? 16 : ((int)(attributes & 3) + 1) << 1;
        uint address;
        if ((attributes & 0x30) == 0x30)
        {
            columns = ((attributes >> 6) & 3) switch
            {
                0 => 320,
                1 => 640,
                2 => 512,
                _ => 1024,
            };
            address = unchecked(graphics + mapLine * (uint)columns * (uint)bitsPerPixel / 16);
        }
        else
        {
            uint low = ReadMemory(tileMap + mapLine);
            ushort high = ReadMemory(extraMap + mapLine / 2);
            high = (mapLine & 1) != 0 ? (ushort)(high >> 8) : (ushort)(high & 255);
            address = unchecked((low | ((uint)high << 16)) + graphics);
        }

        int horizontal = scroll[0];
        if ((control & 0x10) != 0)
        {
            horizontal += (short)rowScroll[(int)(scanline & 255)];
        }
        bool blend = (control & 0x100) != 0;
        byte blendLevel = (control & 0x200) != 0
            ? (byte)((control >> 10) >> 1)
            : BlendLevels[_blendControl & 3];
        uint paletteOffset = (attributes & 0x0f00) >> 4;
        paletteOffset = (paletteOffset >> bitsPerPixel) << bitsPerPixel;
        bool rgb565 = color16 && (attributes & 3) == 1;
        uint mask = bitsPerPixel == 16 ? 0xffffu : (1u << bitsPerPixel) - 1;

        // Read the line as a bit stream from the first visible column, restarting at
        // column 0 when the scroll wraps past the line's end.
        int column = ((clip.MinX + horizontal) % columns + columns) % columns;
        uint bitPosition = (uint)column * (uint)bitsPerPixel;
        uint word = address + bitPosition / 16;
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
