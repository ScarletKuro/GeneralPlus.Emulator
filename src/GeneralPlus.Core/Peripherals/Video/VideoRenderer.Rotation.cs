// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Peripherals.Video;

public sealed partial class VideoRenderer
{
    // sin(k * 5.625 degrees) * 65536 for k = 0-16, a quarter turn: integer so every
    // runtime renders rotated sprites alike.
    private static readonly int[] QuarterSine = [0, 6424, 12785, 19024, 25080, 30893, 36410, 41576, 46341, 50660,
        54491, 57798, 60547, 62714, 64277, 65220, 65536];

    private const int RotatedTile = 64;

    // Source pixels of the current frame's rotated sprites, each in a slot of its own, and
    // the rows decoded so far: neighbouring screen lines cross the same source rows.
    private byte[] _rotatedPixels = [];
    private readonly ulong[] _rotatedRows = new ulong[SpriteCount];
    private int _rotatedCount;

    private void BeginRotatedSprites()
    {
        _rotatedCount = 0;
    }

    private int AddRotatedSprite()
    {
        int slot = _rotatedCount++;
        int length = _rotatedCount * RotatedTile * RotatedTile;
        if (_rotatedPixels.Length < length)
        {
            // Nothing is decoded before the first line is drawn, so there is nothing to keep.
            _rotatedPixels = new byte[Math.Max(length, _rotatedPixels.Length * 2)];
        }
        _rotatedRows[slot] = 0;
        return slot;
    }

    /// <summary>How far the turned rectangle reaches beyond the unrotated box, in whole pixels.</summary>
    private static void SetRotatedMargins(ref PreparedSprite sprite)
    {
        int sine = Math.Abs(Sine(sprite.Angle));
        int cosine = Math.Abs(Sine(sprite.Angle + 16));
        int width = sprite.DrawWidth * cosine + sprite.DrawHeight * sine;
        int height = sprite.DrawWidth * sine + sprite.DrawHeight * cosine;
        sprite.MarginX = RotatedMargin(width, sprite.DrawWidth);
        sprite.MarginY = RotatedMargin(height, sprite.DrawHeight);
    }

    // Half of what a size in 65536ths of a pixel exceeds a whole size by, rounded up.
    private static int RotatedMargin(int rotatedSize, int size)
    {
        int excess = rotatedSize - (size << 16);
        return excess <= 0 ? 0 : (excess + 0x1ffff) >> 17;
    }

    /// <summary>
    /// One scanline of a rotated sprite. Sprite control bit 6 enables rotation; the top six
    /// bits of the X word give the level, turning the sprite clockwise by 5.625 degrees a
    /// step (diving enemies in one game face their direction of travel at exactly that
    /// rate). Mirroring comes first, then the zoomed sprite turns about its centre and shows
    /// whole, also beyond its unrotated box: firmware builds a climbing figure from 64x32
    /// sprites turned a quarter, mirrored and not, that only join up this way.
    /// </summary>
    private void DrawRotatedSpriteLine(in PreparedSprite sprite, uint scanline, uint graphics,
        ReadOnlySpan<ushort> palette)
    {
        int top = sprite.FirstLine - sprite.MarginY;
        int line = (int)((scanline - (uint)top) & SpriteCoordinateMask) - sprite.MarginY;
        if (line >= sprite.DrawHeight + sprite.MarginY)
        {
            return;
        }
        int sine = Sine(sprite.Angle);
        int cosine = Sine(sprite.Angle + 16);
        // Offsets from the box centre in half pixels. The inverse of a clockwise turn on a
        // screen whose y grows downward gives the source position in units of 1/unit pixel.
        int dx = 1 - sprite.DrawWidth - 2 * sprite.MarginX;
        int dy = 2 * line + 1 - sprite.DrawHeight;
        int unit = sprite.Zoom << 12;
        int columns = dx * cosine + dy * sine + sprite.TileWidth * (unit >> 1);
        int rows = dy * cosine - dx * sine + sprite.TileHeight * (unit >> 1);
        // Both positions advance by a constant per pixel: whole pixels and a remainder.
        (int column, int columnPart) = FloorDivide(columns, unit);
        (int columnStep, int columnPartStep) = FloorDivide(2 * cosine, unit);
        (int row, int rowPart) = FloorDivide(rows, unit);
        (int rowStep, int rowPartStep) = FloorDivide(-2 * sine, unit);

        int start = sprite.RotatedSlot * RotatedTile * RotatedTile;
        Span<byte> pixels = _rotatedPixels.AsSpan(start, RotatedTile * RotatedTile);
        ulong decoded = _rotatedRows[sprite.RotatedSlot];
        int flip = sprite.FlipX ? sprite.TileWidth - 1 : 0;
        for (int offset = -sprite.MarginX; offset < sprite.DrawWidth + sprite.MarginX; offset++)
        {
            if ((uint)column < (uint)sprite.TileWidth && (uint)row < (uint)sprite.TileHeight)
            {
                if ((decoded >> row & 1) == 0)
                {
                    DecodeRotatedRow(in sprite, row, graphics, pixels);
                    decoded |= 1ul << row;
                }
                int destination = (sprite.X + offset) & SpriteCoordinateMask;
                if (destination < sprite.ScreenWidth)
                {
                    // Tile sizes are powers of two, so the exclusive or mirrors the column.
                    int source = pixels[row * RotatedTile + (column ^ flip)];
                    Plot(destination, palette[(int)sprite.PaletteOffset + source], sprite.Blend, sprite.BlendLevel);
                }
            }

            column += columnStep;
            columnPart += columnPartStep;
            if (columnPart >= unit)
            {
                columnPart -= unit;
                column++;
            }
            row += rowStep;
            rowPart += rowPartStep;
            if (rowPart >= unit)
            {
                rowPart -= unit;
                row++;
            }
        }
        _rotatedRows[sprite.RotatedSlot] = decoded;
    }

    private void DecodeRotatedRow(in PreparedSprite sprite, int row, uint graphics, Span<byte> pixels)
    {
        Span<ushort> source = stackalloc ushort[RotatedTile];
        DecodeTileRow(graphics, sprite.Tile, (uint)row, sprite.FlipY, sprite.TileHeight,
            sprite.TileWidth, sprite.BitsPerPixel, sprite.WordsPerRow, sprite.WordsPerTile, source);
        Span<byte> target = pixels.Slice(row * RotatedTile, sprite.TileWidth);
        for (int column = 0; column < target.Length; column++)
        {
            target[column] = (byte)source[column];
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

    private static (int Quotient, int Remainder) FloorDivide(int value, int divisor)
    {
        (int quotient, int remainder) = Math.DivRem(value, divisor);
        return remainder < 0 ? (quotient - 1, remainder + divisor) : (quotient, remainder);
    }
}
