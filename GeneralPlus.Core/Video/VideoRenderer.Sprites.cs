// SPDX-License-Identifier: BSD-3-Clause
// Managed adaptation of src/renderer.cpp. Copyright David Haywood, Ryan Holtz.
namespace GeneralPlus.Core.Video;

public sealed partial class VideoRenderer
{
    public void DrawSprites(
        bool readFromChipSelect,
        int extendedMode,
        uint paletteBank,
        bool highResolution,
        ClipRectangle clip,
        uint scanline,
        int priority,
        uint graphics,
        ReadOnlySpan<ushort> palette,
        ReadOnlySpan<ushort> sprites)
    {
        // The reference forwards cliprect into its tile-strip routine, where
        // it is unused. Keep the public argument without inventing clipping.
        if ((_spriteControl & 1) == 0)
        {
            return;
        }

        int limit = (_spriteControl & 0xff00) >> 8;
        if (limit == 0)
        {
            limit = 256;
        }
        for (int index = 0; index < limit; index++)
        {
            DrawSprite(readFromChipSelect, extendedMode, paletteBank, highResolution,
                scanline, priority, graphics, index * 4, palette, sprites);
        }
    }

    private void DrawSprite(
        bool readFromChipSelect,
        int extendedMode,
        uint paletteBank,
        bool highResolution,
        uint scanline,
        int priority,
        uint graphics,
        int address,
        ReadOnlySpan<ushort> palette,
        ReadOnlySpan<ushort> sprites)
    {
        uint tile = sprites[address];
        int x = (short)sprites[address + 1];
        int y = (short)sprites[address + 2];
        ushort attributes = sprites[address + 3];
        if (tile == 0 || ((attributes & 0x3000) >> 12) != priority)
        {
            return;
        }

        int screenWidth = highResolution ? 640 : 320;
        int screenHeight = highResolution ? 512 : 256;
        int mask = highResolution ? 0x3ff : 0x1ff;
        int tileHeight = 8 << ((attributes & 0xc0) >> 6);
        int tileWidth = 8 << ((attributes & 0x30) >> 4);
        if ((_spriteControl & 2) == 0)
        {
            int coordinateWidth = SpriteCoordinateWidth > 0 ? SpriteCoordinateWidth : screenWidth;
            int coordinateHeight = SpriteCoordinateHeight > 0 ? SpriteCoordinateHeight : screenHeight;
            x = coordinateWidth / 2 + x - tileWidth / 2;
            y = coordinateHeight / 2 - y - tileHeight / 2;
        }

        x &= mask;
        y &= mask;
        int firstLine = y;
        int lastLine = (y + tileHeight - 1) & mask;
        bool blend = (attributes & 0x4000) != 0;
        bool flipX = (attributes & 4) != 0;
        bool flipY = (attributes & 8) != 0;
        int bitsPerPixel = ((attributes & 3) + 1) << 1;
        int wordsPerRow = bitsPerPixel * tileWidth / 16;
        int wordsPerTile = wordsPerRow * tileHeight;

        // Extended attributes supply the blend level in both modes, replacing
        // the global blend setting even when the extended tile address is zero.
        ushort extra;
        if ((_videoControl & 0x200) != 0)
        {
            flipX = false;
            flipY = false;
            extra = sprites[address + 0x400];
        }
        else
        {
            extra = sprites[address / 4 + 0x400];
        }

        tile |= (uint)(extra & 255) << 16;
        byte blendLevel = (byte)(((extra & 0x3f00) >> 8) >> 1);
        if ((_spriteControl & 0x10) != 0)
        {
            wordsPerTile = 8;
        }
        else
        {
            tile &= 0xffff;
        }

        uint paletteOffset = (uint)((attributes & 0x0f00) >> 4);
        if ((paletteBank & 1) != 0 && extendedMode != 2)
        {
            paletteOffset |= 0x100;
        }
        if ((attributes & 0x8000) != 0)
        {
            paletteOffset |= 0x200;
        }

        paletteOffset = (paletteOffset >> bitsPerPixel) << bitsPerPixel;
        if (firstLine < lastLine)
        {
            DrawVisibleStrip(firstLine, lastLine, palette);
        }
        else
        {
            DrawVisibleStrip(firstLine - (screenHeight << 1), lastLine, palette);
            DrawVisibleStrip(firstLine, lastLine + (screenHeight << 1), palette);
        }

        void DrawVisibleStrip(int first, int last, ReadOnlySpan<ushort> colors)
        {
            int line = unchecked((int)scanline - first);
            if (line >= 0 && scanline <= last)
            {
                DrawTileStrip(readFromChipSelect, screenWidth, mask, blend, flipX,
                    tileHeight, tileWidth, graphics, tile, (uint)line, x, flipY,
                    paletteOffset, bitsPerPixel, wordsPerRow, wordsPerTile, colors, blendLevel);
            }
        }
    }
}
