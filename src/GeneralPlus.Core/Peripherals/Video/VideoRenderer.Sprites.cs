// SPDX-License-Identifier: BSD-3-Clause
// Managed adaptation of src/renderer.cpp. Copyright David Haywood, Ryan Holtz.
namespace GeneralPlus.Core.Peripherals.Video;

/// <summary>
/// Sprites. Each sprite is prepared once (geometry, palette, tile layout)
/// and then drawn line by line. A frame render prepares all sprites before
/// its first line, since sprite RAM and video registers cannot change during
/// it, and visits only sprites of each priority on every line.
/// </summary>
public sealed partial class VideoRenderer
{
    private const int SpriteCount = 256;
    private const int Priorities = 4;

    // Sprites of the current frame render, by priority in sprite order.
    private readonly PreparedSprite[] _framePrepared = new PreparedSprite[SpriteCount];
    private readonly int[] _framePreparedStart = new int[Priorities + 1];

    /// <summary>Number of sprites the controller draws; zero while sprites are disabled.</summary>
    private int SpriteLimit()
    {
        if ((_spriteControl & 1) == 0)
        {
            return 0;
        }
        int limit = (_spriteControl & 0xff00) >> 8;
        return limit == 0 ? SpriteCount : limit;
    }

    /// <summary>Prepare every drawable sprite of a frame, by priority in sprite order.</summary>
    private void PrepareFrameSprites(uint paletteBank, ReadOnlySpan<ushort> sprites)
    {
        // Each slot belongs to one priority, so all groups together contain
        // at most SpriteCount sprites. Keep them in consecutive slices.
        int count = 0;
        BeginRotatedSprites();
        int limit = SpriteLimit();
        for (int priority = 0; priority < Priorities; priority++)
        {
            _framePreparedStart[priority] = count;
            for (int index = 0; index < limit; index++)
            {
                if (TryPrepareSprite(paletteBank, priority, index * 4, sprites,
                    out PreparedSprite sprite))
                {
                    if (sprite.Angle != 0)
                    {
                        sprite.RotatedSlot = AddRotatedSprite();
                        SetRotatedMargins(ref sprite);
                    }
                    _framePrepared[count++] = sprite;
                }
            }
        }
        _framePreparedStart[Priorities] = count;
    }

    /// <summary>Draw one scanline of the frame's prepared sprites of a priority.</summary>
    private void DrawFrameSprites(int priority, uint scanline, uint graphics,
        ReadOnlySpan<ushort> palette)
    {
        int start = _framePreparedStart[priority];
        ReadOnlySpan<PreparedSprite> prepared = _framePrepared.AsSpan(start, _framePreparedStart[priority + 1] - start);
        foreach (ref readonly PreparedSprite sprite in prepared)
        {
            DrawSpriteLine(in sprite, scanline, graphics, palette);
        }
    }

    /// <summary>
    /// Everything about a sprite that does not depend on the scanline. False
    /// when the sprite slot is empty or belongs to another priority.
    /// </summary>
    private bool TryPrepareSprite(
        uint paletteBank,
        int priority,
        int address,
        ReadOnlySpan<ushort> sprites,
        out PreparedSprite sprite)
    {
        sprite = default;
        uint tile = sprites[address];
        ushort rawX = sprites[address + 1];
        ushort rawY = sprites[address + 2];
        ushort attributes = sprites[address + 3];
        // The top six bits of the X and Y words hold the rotation angle and the
        // zoom when sprite control bits 6 and 7 enable them, and further corner
        // coordinates in the virtual 3D mode, where both flip bits set re-enable
        // rotation and zoom instead. The coordinate is then the low ten bits.
        bool virtual3D = (_videoControl & 0x200) != 0;
        bool transforms = !virtual3D || (attributes & 0x0c) == 0x0c;
        bool rotates = transforms && (_spriteControl & 0x40) != 0;
        bool zooms = transforms && (_spriteControl & 0x80) != 0;
        int x = virtual3D || rotates ? TenBitCoordinate(rawX) : (short)rawX;
        int y = virtual3D || zooms ? TenBitCoordinate(rawY) : (short)rawY;
        int zoom = zooms ? SpriteZoom(rawY >> 10) : 32;
        if (tile == 0 || ((attributes & 0x3000) >> 12) != priority)
        {
            return false;
        }

        const int screenWidth = 320;
        const int screenHeight = 256;
        // Positions wrap in a 512-line space but a sprite whose
        // coordinate words carry zoom or rotation has 10-bit coordinates and wraps
        // at 1024: a game parks zoomed furniture of other floors at Y 550 and up,
        // which the device does not show on its 240-line screen.
        int mask = zooms || rotates ? 0x3ff : 0x1ff;
        int tileHeight = 8 << ((attributes & 0xc0) >> 6);
        int tileWidth = 8 << ((attributes & 0x30) >> 4);
        int drawWidth = Math.Max(1, tileWidth * zoom / 32);
        int drawHeight = Math.Max(1, tileHeight * zoom / 32);
        if ((_spriteControl & 2) == 0)
        {
            x = _spriteCoordinateWidth / 2 + x - drawWidth / 2;
            y = screenHeight / 2 - y - drawHeight / 2;
        }
        else
        {
            // Zoom scales about the sprite's centre: X and Y place the
            // unzoomed sprite. Firmware composes scenes from zoomed sprites of
            // different sizes that only line up this way.
            x -= (drawWidth - tileWidth) / 2;
            y -= (drawHeight - tileHeight) / 2;
        }
        if (zooms && !rotates)
        {
            x -= ZoomPivotOffset(tileWidth, drawWidth);
            y -= ZoomPivotOffset(tileHeight, drawHeight);
        }

        x &= mask;
        y &= mask;
        bool flipX = (attributes & 4) != 0;
        bool flipY = (attributes & 8) != 0;
        int bitsPerPixel = ((attributes & 3) + 1) << 1;
        int wordsPerRow = bitsPerPixel * tileWidth / 16;
        int wordsPerTile = wordsPerRow * tileHeight;

        // With sprite control bit 2 the extended attributes supply a 64-level
        // blend level, in both address modes and even when the extended tile
        // address is zero; without it the 4-level register 0x702a applies.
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
        if ((_spriteControl & 0x10) != 0)
        {
            wordsPerTile = 8;
        }
        else
        {
            tile &= 0xffff;
        }

        uint paletteOffset = (uint)((attributes & 0x0f00) >> 4);
        bool upperPalette = _paletteSelection ? (extra & 0x80) != 0 : (paletteBank & 1) != 0;
        if (upperPalette)
        {
            paletteOffset |= 0x100;
        }
        if ((attributes & 0x8000) != 0)
        {
            paletteOffset |= 0x200;
        }

        sprite = new PreparedSprite
        {
            Tile = tile,
            X = x,
            FirstLine = y,
            LastLine = (y + drawHeight - 1) & mask,
            ScreenWidth = screenWidth,
            Mask = mask,
            TileWidth = tileWidth,
            TileHeight = tileHeight,
            Zoom = zoom,
            DrawWidth = drawWidth,
            DrawHeight = drawHeight,
            Angle = rotates ? rawX >> 10 : 0,
            PaletteOffset = (paletteOffset >> bitsPerPixel) << bitsPerPixel,
            BitsPerPixel = bitsPerPixel,
            WordsPerRow = wordsPerRow,
            WordsPerTile = wordsPerTile,
            BlendLevel = (_spriteControl & 4) != 0
                ? (byte)(((extra & 0x3f00) >> 8) >> 1)
                : BlendLevels[_blendControl & 3],
            Blend = (attributes & 0x4000) != 0,
            FlipX = flipX,
            FlipY = flipY
        };
        return true;
    }

    /// <summary>
    /// How much further than the centre rule a dimension of a sprite zoomed
    /// without rotation moves: 64-pixel dimensions scale about a point 5/8 of
    /// the way across rather than the middle, the others about the middle.
    /// </summary>
    /// <remarks>
    /// Measured from firmware, not documented: a game that zooms rooms to 2x
    /// with rotation off adds 0, 8 and 32 pixels to the positions of 16-, 32-
    /// and 64-pixel sprites so that they keep their 1x layout. Centre scaling
    /// accounts for 0, 8 and 24; the further 8 for 64-pixel sprites is an
    /// eighth of their growth. Other zoom levels are assumed to scale the same
    /// way. With rotation enabled, zoom is about the exact centre: other games
    /// pulse 64-pixel sprites in place.
    /// </remarks>
    private static int ZoomPivotOffset(int size, int drawSize)
    {
        return size == 64 ? (drawSize - size) / 8 : 0;
    }

    /// <summary>A coordinate in the low ten bits of a sprite word, signed.</summary>
    private static int TenBitCoordinate(ushort word)
    {
        return ((word & 0x3ff) ^ 0x200) - 0x200;
    }

    /// <summary>Draw the sprite's row on a scanline, if it covers it; sprites wrap vertically.</summary>
    private void DrawSpriteLine(in PreparedSprite sprite, uint scanline, uint graphics,
        ReadOnlySpan<ushort> palette)
    {
        if (sprite.Angle != 0)
        {
            DrawRotatedSpriteLine(in sprite, scanline, graphics, palette);
            return;
        }
        if (sprite.Zoom != 32)
        {
            DrawZoomedSpriteLine(in sprite, scanline, graphics, palette);
            return;
        }
        if (sprite.FirstLine < sprite.LastLine)
        {
            DrawSpriteStrip(in sprite, sprite.FirstLine, sprite.LastLine, scanline, graphics, palette);
        }
        else
        {
            int wrap = sprite.Mask + 1;
            DrawSpriteStrip(in sprite, sprite.FirstLine - wrap, sprite.LastLine, scanline, graphics, palette);
            DrawSpriteStrip(in sprite, sprite.FirstLine, sprite.LastLine + wrap, scanline, graphics, palette);
        }
    }

    private void DrawSpriteStrip(in PreparedSprite sprite, int first, int last, uint scanline,
        uint graphics, ReadOnlySpan<ushort> palette)
    {
        int line = unchecked((int)scanline - first);
        if (line >= 0 && scanline <= last)
        {
            int row = sprite.FlipY ? sprite.TileHeight - 1 - line : line;
            uint address = unchecked(graphics + (uint)sprite.WordsPerTile * sprite.Tile + (uint)(sprite.WordsPerRow * row));
            DrawTileRow(sprite.ScreenWidth, sprite.Mask, sprite.TileWidth, address, sprite.X, sprite.BitsPerPixel,
                palette.Slice((int)sprite.PaletteOffset, 1 << sprite.BitsPerPixel), sprite.FlipX, sprite.Blend,
                sprite.BlendLevel);
        }
    }

    /// <summary>
    /// Every row of a zoomed sprite that falls on a scanline. Coordinates wrap
    /// at the coordinate space, so a sprite zoomed taller than it covers some
    /// scanlines with more than one row; later rows draw over earlier ones.
    /// </summary>
    private void DrawZoomedSpriteLine(in PreparedSprite sprite, uint scanline, uint graphics,
        ReadOnlySpan<ushort> palette)
    {
        int space = sprite.Mask + 1;
        for (int line = (int)((scanline - (uint)sprite.FirstLine) & (uint)sprite.Mask); line < sprite.DrawHeight; line += space)
        {
            DrawZoomedSpriteRow(in sprite, (uint)(line * 32 / sprite.Zoom), graphics, palette);
        }
    }

    /// <summary>
    /// Zoom in 32nds from a sprite's 6-bit zoom field, alike in both directions,
    /// n being the low five bits: codes 32-63 enlarge by 1 + n / 4, codes 1-31
    /// shrink to n / 32, and code 0 is full size.
    /// </summary>
    /// <remarks>
    /// The GPL95100UA datasheet gives 64 levels from 1/32 to 8.75 times; 8.75 is
    /// 1 + 31 / 4. Firmware places sprites with 0 at full size, 36 at twice and
    /// 44 at four times their size, and animates shrinking sprites smoothly
    /// through 32, 31, 30 and on down to 1 before removing them.
    /// </remarks>
    private static int SpriteZoom(int zoom)
    {
        int n = zoom & 0x1f;
        if ((zoom & 0x20) != 0)
        {
            return 32 + n * 8;
        }
        return n == 0 ? 32 : n;
    }

    /// <summary>One screen row of a zoomed sprite: a source row decoded, then each screen pixel taken from its source column.</summary>
    private void DrawZoomedSpriteRow(in PreparedSprite sprite, uint sourceLine, uint graphics,
        ReadOnlySpan<ushort> palette)
    {
        Span<ushort> row = stackalloc ushort[64];
        DecodeTileRow(graphics, sprite.Tile, sourceLine, sprite.FlipY, sprite.TileHeight,
            sprite.TileWidth, sprite.BitsPerPixel, sprite.WordsPerRow, sprite.WordsPerTile, row);
        for (int offset = 0; offset < sprite.DrawWidth; offset++)
        {
            int column = offset * 32 / sprite.Zoom;
            if (sprite.FlipX)
            {
                column = sprite.TileWidth - 1 - column;
            }
            int destination = (sprite.X + offset) & sprite.Mask;
            if (destination < sprite.ScreenWidth)
            {
                Plot(destination, palette[(int)(sprite.PaletteOffset + row[column])], sprite.Blend, sprite.BlendLevel);
            }
        }
    }
}
