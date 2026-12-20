// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Peripherals.Video;

public sealed partial class VideoRenderer
{
    // sin(k * 5.625 degrees) * 65536 for k = 0-16, a quarter turn: integer so every
    // runtime renders rotated sprites alike.
    private static readonly int[] QuarterSine = [0, 6424, 12785, 19024, 25080, 30893, 36410, 41576, 46341, 50660,
        54491, 57798, 60547, 62714, 64277, 65220, 65536];

    /// <summary>
    /// One scanline of a rotated sprite. Sprite control bit 6 enables rotation; the top six
    /// bits of the X word give the level, turning the sprite clockwise by 5.625 degrees a
    /// step (diving enemies in one game face their direction of travel at exactly that
    /// rate). The sprite turns about its centre within its own, zoomed, box: corners that
    /// rotate outside the box are not drawn, which is an assumption.
    /// </summary>
    private void DrawRotatedSpriteLine(in PreparedSprite sprite, bool readFromChipSelect, uint scanline, uint graphics,
        ReadOnlySpan<ushort> palette)
    {
        int line = (int)((scanline - (uint)sprite.FirstLine) & (uint)sprite.Mask);
        if (line >= sprite.DrawHeight)
        {
            return;
        }
        long sine = Sine(sprite.Angle);
        long cosine = Sine(sprite.Angle + 16);
        long scale = (long)sprite.Zoom << 16;
        // Half-pixel units about the box centre; source rows are decoded once each.
        int dy = 2 * line + 1 - sprite.DrawHeight;
        Span<ushort> rows = stackalloc ushort[64 * 64];
        Span<bool> decoded = stackalloc bool[64];
        for (int offset = 0; offset < sprite.DrawWidth; offset++)
        {
            int dx = 2 * offset + 1 - sprite.DrawWidth;
            // The inverse of a clockwise turn on a screen whose y grows downward.
            int column = FloorDivide((FloorDivide((dx * cosine + dy * sine) * 32, scale)) + sprite.TileWidth, 2);
            int row = FloorDivide((FloorDivide((dy * cosine - dx * sine) * 32, scale)) + sprite.TileHeight, 2);
            if (column < 0 || column >= sprite.TileWidth || row < 0 || row >= sprite.TileHeight)
            {
                continue;
            }
            Span<ushort> source = rows.Slice(row * 64, 64);
            if (!decoded[row])
            {
                DecodeTileRow(readFromChipSelect, graphics, sprite.Tile, (uint)row, sprite.FlipY, sprite.TileHeight,
                    sprite.TileWidth, sprite.BitsPerPixel, sprite.WordsPerRow, sprite.WordsPerTile, source);
                decoded[row] = true;
            }
            if (sprite.FlipX)
            {
                column = sprite.TileWidth - 1 - column;
            }
            int destination = (sprite.X + offset) & sprite.Mask;
            if (destination < sprite.ScreenWidth)
            {
                Plot(destination, palette[(int)(sprite.PaletteOffset + source[column])], sprite.Blend, sprite.BlendLevel);
            }
        }
    }

    // sin(level * 5.625 degrees) * 65536 for any level, from the quarter-turn table.
    private static int Sine(int level)
    {
        level &= 63;
        return level switch
        {
            <= 16 => QuarterSine[level],
            <= 32 => QuarterSine[32 - level],
            <= 48 => -QuarterSine[level - 32],
            _ => -QuarterSine[64 - level],
        };
    }

    private static int FloorDivide(long value, long divisor)
    {
        long quotient = value / divisor;
        return (int)(value % divisor != 0 && (value < 0) != (divisor < 0) ? quotient - 1 : quotient);
    }
}
