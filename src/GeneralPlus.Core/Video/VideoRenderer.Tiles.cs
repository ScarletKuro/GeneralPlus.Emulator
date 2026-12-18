// SPDX-License-Identifier: BSD-3-Clause
// Managed adaptation of src/renderer.cpp. Copyright David Haywood, Ryan Holtz.
using System.Runtime.CompilerServices;

namespace GeneralPlus.Core.Video;

public sealed partial class VideoRenderer
{
    private static readonly byte[] BlendLevels = [8, 16, 24, 32];

    /// <summary>
    /// Draws one scanline of a tile page into the line buffer if the page is enabled
    /// and has the given priority, handling bitmap line mode, vertical compression and row scroll.
    /// </summary>
    /// <param name="readFromChipSelect">Read graphics through <see cref="ReadCpu"/> and <see cref="ReadChipSelect"/> instead of the CPU bus.</param>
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
    public void DrawPage(
        bool readFromChipSelect,
        ClipRectangle clip,
        uint scanline,
        int priority,
        ushort graphicsHigh,
        ushort graphicsLow,
        ReadOnlySpan<ushort> scroll,
        ReadOnlySpan<ushort> map,
        ReadOnlySpan<ushort> palette,
        ReadOnlySpan<ushort> rowScroll)
    {
        uint attributes = map[0];
        uint control = map[1];
        if ((control & 8) == 0 || ((attributes & 0x3000) >> 12) != priority)
        {
            return;
        }

        uint graphics = (_videoControl & 0x40) != 0
            ? ((uint)(graphicsHigh & 0x7ff) << 16) | graphicsLow
            : (uint)graphicsLow * 64;
        if ((control & 1) != 0)
        {
            DrawLineMap(readFromChipSelect, clip, scanline, graphics, scroll, map, palette);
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

        int totalWidth = (attributes & 0x8000) != 0 ? 1024 : 512;
        uint yMask = (attributes & 0x8000) != 0 ? 512u : 256u;
        int screenWidth = (attributes & 0x8000) != 0 ? 640 : 320;
        if ((attributes & 0x4000) != 0)
        {
            yMask <<= 1;
        }

        yMask--;
        uint tileMap = map[2];
        uint extraMap = map[3];
        int widthShift = (int)((attributes & 0x30) >> 4);
        int tileHeight = 8 << (int)((attributes & 0xc0) >> 6);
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
            realScroll += (short)rowScroll[(int)(logicalLine & 255)];
        }

        int upperScroll = realScroll >> (widthShift + 3);
        int end = (screenWidth + tileWidth) / tileWidth;
        for (int x = 0; x < end; x++)
        {
            int mapX = (x + upperScroll) & (tilesPerRow - 1);
            uint tileAddress = (uint)mapX + (uint)tilesPerRow * tileY;
            uint tile = (control & 4) != 0 ? ReadMemory(tileMap) : ReadMemory(tileMap + tileAddress);
            if (tile == 0 && (_videoControl & 2) != 0)
            {
                continue;
            }

            uint tileAttributes = attributes;
            uint tileControl = control;
            if ((_videoControl & 4) != 0 || (tileControl & 2) == 0)
            {
                ushort extra = (tileControl & 4) != 0
                    ? ReadMemory(extraMap)
                    : ReadMemory(extraMap + tileAddress / 2);
                if ((mapX & 1) != 0)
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

            uint paletteOffset = (tileAttributes & 0x0f00) >> 4;
            if ((graphicsHigh & 0x8000) != 0)
            {
                paletteOffset |= 0x200;
            }

            paletteOffset = (paletteOffset >> bitsPerPixel) << bitsPerPixel;
            int drawX = x * tileWidth - (realScroll & (tileWidth - 1));
            DrawTileStrip(readFromChipSelect, screenWidth, totalWidth - 1,
                (tileControl & 0x100) != 0, (tileAttributes & 4) != 0,
                tileHeight, tileWidth, graphics, tile, tileLine, drawX, (tileAttributes & 8) != 0,
                paletteOffset, bitsPerPixel, wordsPerRow, wordsPerTile, palette, blendLevel);
        }
    }

    private void DrawTileStrip(
        bool readFromChipSelect,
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
                ushort value;
                if (!readFromChipSelect)
                {
                    value = ReadMemory(address++ & MemoryAddressMask);
                }
                else
                {
                    uint masked = address & 0x7ffffff;
                    value = masked < ChipSelectBase ? ReadCpu(masked) : ReadChipSelect(masked - ChipSelectBase);
                    address++;
                }

                value = (ushort)((value << 8) | (value >> 8));
                bits |= (uint)value << (bitsPerPixel - availableBits);
                availableBits += 16;
            }

            availableBits -= bitsPerPixel;
            uint colorIndex = paletteOffset + (bits >> 16);
            bits &= 0xffff;
            if (destination < screenWidth)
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
    private void DecodeTileRow(bool readFromChipSelect, uint graphics, uint tile, uint tileLine, bool flipY,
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
                ushort value;
                if (!readFromChipSelect)
                {
                    value = ReadMemory(address++ & MemoryAddressMask);
                }
                else
                {
                    uint masked = address & 0x7ffffff;
                    value = masked < ChipSelectBase ? ReadCpu(masked) : ReadChipSelect(masked - ChipSelectBase);
                    address++;
                }
                value = (ushort)((value << 8) | (value >> 8));
                bits |= (uint)value << (bitsPerPixel - availableBits);
                availableBits += 16;
            }
            availableBits -= bitsPerPixel;
            row[x] = (ushort)(bits >> 16);
            bits &= 0xffff;
        }
    }

    private void DrawLineMap(
        bool readFromChipSelect,
        ClipRectangle clip,
        uint scanline,
        uint graphics,
        ReadOnlySpan<ushort> scroll,
        ReadOnlySpan<ushort> map,
        ReadOnlySpan<ushort> palette)
    {
        // Keep the reference's exclusive final line in this mode.
        if (scanline < clip.MinY || scanline >= clip.MaxY)
        {
            return;
        }

        uint realLine = (scanline + scroll[1]) & 255;
        uint tile = ReadMemory(map[2] + realLine);
        ushort upper = ReadMemory(map[3] + realLine / 2);
        upper = (scanline & 1) != 0 ? (ushort)(upper >> 8) : (ushort)(upper & 255);
        uint address = unchecked((tile | ((uint)upper << 16)) + graphics);
        if ((map[1] & 0x80) != 0)
        {
            for (uint i = 0; i < 320; i++)
            {
                ushort value = ReadMemory(address + i);
                if ((value & 0x8000) == 0)
                {
                    _line[i] = (ushort)(value & 0x7fff);
                }
            }

            return;
        }

        int bitsPerPixel = ((map[0] & 3) + 1) << 1;
        uint paletteOffset = (uint)((map[0] & 0x0f00) >> 4);
        paletteOffset = (paletteOffset >> bitsPerPixel) << bitsPerPixel;
        uint bits = 0;
        int availableBits = 0;
        for (int x = clip.MinX; x <= clip.MaxX; x++)
        {
            bits <<= bitsPerPixel;
            if (availableBits < bitsPerPixel)
            {
                ushort value;
                if (!readFromChipSelect)
                {
                    value = ReadMemory(address++ & MemoryAddressMask);
                }
                else
                {
                    uint masked = address & 0x7ffffff;
                    value = address < ChipSelectBase
                        ? ReadCpu(masked & 0x3fffff)
                        : ReadChipSelect(masked - ChipSelectBase);
                    // Chip-select linemap reads do not advance the address in the reference.
                }

                value = (ushort)((value << 8) | (value >> 8));
                bits |= (uint)value << (bitsPerPixel - availableBits);
                availableBits += 16;
            }

            availableBits -= bitsPerPixel;
            uint index = paletteOffset + (bits >> 16);
            bits &= 0xffff;
            ushort color = palette[(int)index];
            if ((color & 0x8000) == 0)
            {
                _line[x] = color;
            }
        }
    }
}
