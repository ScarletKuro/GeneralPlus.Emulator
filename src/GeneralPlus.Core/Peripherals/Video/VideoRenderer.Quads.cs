// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Peripherals.Video;

/// <summary>
/// Sprites of the virtual 3D mode (PPU control bit 9): each gives the places of all four
/// corners, and its picture is stretched over the shape between them.
/// </summary>
/// <remarks>
/// The corner format is read off firmware, which draws a zooming picture of several such
/// sprites whose edges have to meet. How the chip picks the pixels in between is not documented:
/// here every line runs evenly between the two edges it crosses, and the edges evenly between corners.
/// </remarks>
public sealed partial class VideoRenderer
{
    private const int Corners = 4;
    private const int Fraction = 16;

    // The corners of the current frame's stretched sprites, clockwise from the picture's top left.
    private readonly (int X, int Y)[] _corners = new (int X, int Y)[SpriteCount * Corners];

    /// <summary>
    /// Reads a stretched sprite's corners. The X and Y words and words 1 to 3 of its entry in the
    /// second bank each hold a ten-bit coordinate, and in their top six bits a part of the three others.
    /// A corner is the sprite's outermost pixel there.
    /// </summary>
    private void PrepareCorners(ref PreparedSprite sprite, ReadOnlySpan<ushort> sprites, int address, int slot)
    {
        int x0 = sprites[address + 1];
        int y0 = sprites[address + 2];
        int x1 = sprites[address + 0x401];
        int x2 = sprites[address + 0x402];
        int x3 = sprites[address + 0x403];
        int y1 = (x0 >> 10) | (((x2 >> 10) & 0x0f) << 6);
        int y2 = (y0 >> 10) | (((x3 >> 10) & 0x0f) << 6);
        int y3 = (x1 >> 10) | ((x2 >> 14) << 6) | ((x3 >> 14) << 8);

        Span<(int X, int Y)> corners = _corners.AsSpan(slot * Corners, Corners);
        corners[0] = PlaceCorner(x0, y0);
        corners[1] = PlaceCorner(x1, y1);
        corners[2] = PlaceCorner(x2, y2);
        corners[3] = PlaceCorner(x3, y3);
        (int left, int top) = corners[0];
        (int right, int bottom) = corners[0];
        foreach ((int x, int y) in corners[1..])
        {
            left = Math.Min(left, x);
            right = Math.Max(right, x);
            top = Math.Min(top, y);
            bottom = Math.Max(bottom, y);
        }
        sprite.IsStretched = true;
        sprite.CornerSlot = slot;
        sprite.X = left;
        sprite.DrawWidth = right - left + 1;
        sprite.FirstLine = top;
        sprite.DrawHeight = bottom - top + 1;
        sprite.LastLine = bottom;
    }

    private (int X, int Y) PlaceCorner(int x, int y)
    {
        x &= SpriteCoordinateMask;
        y &= SpriteCoordinateMask;
        if ((_spriteControl & 2) != 0)
        {
            return (Wrap(x, 0x300), Wrap(y, 0x300));
        }
        return ((_spriteCoordinateWidth / 2) + Wrap(x, 0x200), (_spriteCoordinateHeight / 2) - Wrap(y, 0x200));
    }

    // Coordinates from the limit on are negative.
    private static int Wrap(int coordinate, int limit) => coordinate < limit ? coordinate : coordinate - SpriteCoordinateMask - 1;

    /// <summary>One scanline of a stretched sprite, between the outermost points its edges have on it.</summary>
    private void DrawStretchedSpriteLine(in PreparedSprite sprite, int scanline, uint graphics, ReadOnlySpan<ushort> palette)
    {
        if (scanline < sprite.FirstLine || scanline > sprite.LastLine)
        {
            return;
        }
        ReadOnlySpan<(int X, int Y)> corners = _corners.AsSpan(sprite.CornerSlot * Corners, Corners);
        var left = new EdgePoint { X = int.MaxValue };
        var right = new EdgePoint { X = int.MinValue };
        for (int corner = 0; corner < Corners; corner++)
        {
            (int X, int Y) from = corners[corner];
            (int X, int Y) to = corners[(corner + 1) % Corners];
            if (scanline < Math.Min(from.Y, to.Y) || scanline > Math.Max(from.Y, to.Y))
            {
                continue;
            }
            // A level edge ends where its neighbours cross the line.
            int share = from.Y == to.Y ? 0 : (int)(((long)(scanline - from.Y) << Fraction) / (to.Y - from.Y));
            EdgePoint point = PointOnEdge(in sprite, corner, from.X, to.X, share);
            if (point.X < left.X)
            {
                left = point;
            }
            if (point.X > right.X)
            {
                right = point;
            }
        }

        const int half = 1 << (Fraction - 1);
        int start = Math.Max((left.X + half) >> Fraction, 0);
        int end = Math.Min((right.X + half) >> Fraction, sprite.ScreenWidth - 1);
        if (start > end)
        {
            return;
        }
        int width = Math.Max(right.X - left.X, 1);
        int columnStep = (int)(((long)(right.Column - left.Column) << Fraction) / width);
        int rowStep = (int)(((long)(right.Row - left.Row) << Fraction) / width);
        int offset = Math.Max((start << Fraction) - left.X, 0);
        int column = left.Column + half + (int)(((long)offset * columnStep) >> Fraction);
        int row = left.Row + half + (int)(((long)offset * rowStep) >> Fraction);

        Span<byte> pixels = _rotatedPixels.AsSpan(sprite.RotatedSlot * RotatedTile * RotatedTile, RotatedTile * RotatedTile);
        ulong decoded = _rotatedRows[sprite.RotatedSlot];
        ReadOnlySpan<ushort> colors = palette[(int)sprite.PaletteOffset..];
        // Positions advance evenly, so when both ends of the line lie in the picture, all of it does.
        int steps = end - start;
        if (IsInside(column, columnStep, steps, sprite.TileWidth) && IsInside(row, rowStep, steps, sprite.TileHeight))
        {
            int shown = -1;
            ReadOnlySpan<byte> line = default;
            foreach (ref ushort pixel in _line.AsSpan(start, steps + 1))
            {
                int sourceRow = row >> Fraction;
                if (sourceRow != shown)
                {
                    shown = sourceRow;
                    if (((decoded >> sourceRow) & 1) == 0)
                    {
                        DecodeRotatedRow(in sprite, sourceRow, graphics, pixels);
                        decoded |= 1ul << sourceRow;
                    }
                    line = pixels.Slice(sourceRow * RotatedTile, RotatedTile);
                }
                Plot(ref pixel, colors[line[column >> Fraction]], sprite.Blend, sprite.BlendLevel);
                column += columnStep;
                row += rowStep;
            }
            _rotatedRows[sprite.RotatedSlot] = decoded;
            return;
        }
        for (int x = start; x <= end; x++)
        {
            int sourceRow = Math.Clamp(row >> Fraction, 0, sprite.TileHeight - 1);
            int sourceColumn = Math.Clamp(column >> Fraction, 0, sprite.TileWidth - 1);
            if (((decoded >> sourceRow) & 1) == 0)
            {
                DecodeRotatedRow(in sprite, sourceRow, graphics, pixels);
                decoded |= 1ul << sourceRow;
            }
            int source = pixels[(sourceRow * RotatedTile) + sourceColumn];
            Plot(x, colors[source], sprite.Blend, sprite.BlendLevel);
            column += columnStep;
            row += rowStep;
        }
        _rotatedRows[sprite.RotatedSlot] = decoded;
    }

    // Whether a position and the one a number of steps on, in 65536ths, are both within a size.
    private static bool IsInside(int position, int step, int steps, int size)
    {
        long last = position + ((long)step * steps);
        return position >= 0 && last >= 0 && position >> Fraction < size && last >> Fraction < size;
    }

    // The point a share of the way, in 65536ths, along the edge from a corner to the next one.
    private static EdgePoint PointOnEdge(in PreparedSprite sprite, int corner, int from, int to, int share)
    {
        int lastColumn = sprite.TileWidth - 1;
        int lastRow = sprite.TileHeight - 1;
        return new EdgePoint
        {
            X = (from << Fraction) + (share * (to - from)),
            Column = corner switch
            {
                0 => share * lastColumn,
                1 => lastColumn << Fraction,
                2 => (lastColumn << Fraction) - (share * lastColumn),
                _ => 0
            },
            Row = corner switch
            {
                0 => 0,
                1 => share * lastRow,
                2 => lastRow << Fraction,
                _ => (lastRow << Fraction) - (share * lastRow)
            }
        };
    }
}
