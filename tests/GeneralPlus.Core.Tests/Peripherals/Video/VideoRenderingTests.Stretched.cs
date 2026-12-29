// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Video;
using Xunit;

namespace GeneralPlus.Core.Tests.Peripherals.Video;

public sealed partial class VideoRenderingTests
{
    private const int StretchedSize = 16;

    // A 16 by 16 sprite in 16 colours whose corners are given clockwise from its top left,
    // in coordinates from the top left of the screen.
    private static uint[] DrawStretched(ushort[] memory, ushort[] palette, (int X, int Y)[] corners, int flips = 0)
    {
        var sprites = new ushort[4096];
        memory[0x7042] = 3;
        memory[0x707f] = 0x240;
        memory[0x702d] = 1;
        (int x0, int y0) = corners[0];
        (int x1, int y1) = corners[1];
        (int x2, int y2) = corners[2];
        (int x3, int y3) = corners[3];
        sprites[0] = 1;
        sprites[1] = (ushort)((x0 & 0x3ff) | ((y1 & 0x3f) << 10));
        sprites[2] = (ushort)((y0 & 0x3ff) | ((y2 & 0x3f) << 10));
        sprites[3] = (ushort)(0x51 | (flips << 2));
        sprites[0x401] = (ushort)((x1 & 0x3ff) | ((y3 & 0x3f) << 10));
        sprites[0x402] = (ushort)((x2 & 0x3ff) | (((y1 >> 6) & 0x0f) << 10) | (((y3 >> 6) & 3) << 14));
        sprites[0x403] = (ushort)((x3 & 0x3ff) | (((y2 >> 6) & 0x0f) << 10) | (((y3 >> 8) & 3) << 14));

        var pixels = new uint[320 * 240];
        new VideoRenderer(memory).Render(memory, palette, sprites, pixels, 320, 240);
        return pixels;
    }

    private static uint StretchedPixel(ushort[] memory, ushort[] palette, int column, int row)
    {
        uint address = TileGraphics + (uint)(4 * (StretchedSize + row));
        return ExpectedColor(palette[PackedPixel(memory, address, column, 4)], blend: false, 32);
    }

    // Corners at the sprite's own size, with sides changed, and with coordinates that need the
    // parts kept in the other words.
    [Theory]
    [InlineData(40, 30, false, false)]
    [InlineData(40, 30, true, false)]
    [InlineData(40, 30, false, true)]
    [InlineData(280, 200, false, false)]
    [InlineData(-7, -5, false, false)]
    public void AStretchedSpriteOfItsOwnSizeShowsEveryPixel(int left, int top, bool mirrored, bool upsideDown)
    {
        var random = new Random(1);
        ushort[] memory = RandomTileMemory(random);
        ushort[] palette = RandomPalette(random);
        const int last = StretchedSize - 1;
        int near = mirrored ? left + last : left;
        int far = mirrored ? left : left + last;
        int first = upsideDown ? top + last : top;
        int final = upsideDown ? top : top + last;

        uint[] pixels = DrawStretched(memory, palette, [(near, first), (far, first), (far, final), (near, final)]);

        for (int y = 0; y < 240; y++)
        {
            for (int x = 0; x < 320; x++)
            {
                int column = mirrored ? left + last - x : x - left;
                int row = upsideDown ? top + last - y : y - top;
                bool inside = column is >= 0 and <= last && row is >= 0 and <= last;
                uint expected = inside ? StretchedPixel(memory, palette, column, row) : 0xff000000;
                Assert.True(pixels[(y * 320) + x] == expected, $"Column {x}, line {y}: {pixels[(y * 320) + x]:x8}, expected {expected:x8}.");
            }
        }
    }

    /// <summary>A trapezoid as of a road running away: each line spans its two edges and shows one row of the picture.</summary>
    [Fact]
    public void AStretchedSpriteFillsTheShapeBetweenItsCorners()
    {
        var random = new Random(2);
        ushort[] memory = RandomTileMemory(random);
        // Opaque everywhere, so the outline shows.
        ushort[] palette = [.. RandomPalette(random).Select(color => (ushort)((color & 0x7fff) | 0x0421))];

        uint[] pixels = DrawStretched(memory, palette, [(140, 60), (180, 60), (260, 140), (60, 140)]);

        for (int y = 0; y < 240; y++)
        {
            int half = y is >= 60 and <= 140 ? 20 + (y - 60) : -1;
            int[] drawn = [.. Enumerable.Range(0, 320).Where(x => pixels[(y * 320) + x] != 0xff000000)];
            Assert.Equal(half < 0 ? 0 : (2 * half) + 1, drawn.Length);
            if (half >= 0)
            {
                Assert.Equal((160 - half, 160 + half), (drawn[0], drawn[^1]));
                int row = (int)(((y - 60) / 80.0 * (StretchedSize - 1)) + 0.5);
                Assert.Equal(StretchedPixel(memory, palette, 0, row), pixels[(y * 320) + 160 - half]);
                Assert.Equal(StretchedPixel(memory, palette, StretchedSize - 1, row), pixels[(y * 320) + 160 + half]);
            }
        }
    }

    // The entry of a tilted wheel's top right quarter, as firmware writes it: its lower corners are
    // 125 and 145 lines below the middle, in different 64-line parts of the picture.
    [Fact]
    public void ATiltedSpriteKeepsItsShape()
    {
        var random = new Random(4);
        ushort[] memory = RandomTileMemory(random);
        ushort[] palette = [.. RandomPalette(random).Select(color => (ushort)((color & 0x7fff) | 0x0421))];
        var sprites = new ushort[4096];
        memory[0x7042] = 1;
        memory[0x707f] = 0x250;
        memory[0x702d] = 1;
        new ushort[] { 1, 0x03ec, 0x0fac, 0x51 }.CopyTo(sprites, 0);
        new ushort[] { 0, 0xbc28, 0x7c3d, 0xf800 }.CopyTo(sprites, 0x400);

        var pixels = new uint[640 * 480];
        new VideoRenderer(memory).Render(memory, palette, sprites, pixels, 640, 480);

        int[] drawn = [.. Enumerable.Range(0, pixels.Length).Where(index => pixels[index] != 0xff000000)];
        Assert.Equal((320, 401), (drawn[0] / 640, drawn[^1] / 640));
        Assert.Equal((300, 381), (drawn.Min(index => index % 640), drawn.Max(index => index % 640)));
    }

    /// <summary>Both flip bits select an ordinary sprite in this mode, which they do not turn.</summary>
    [Fact]
    public void BothFlipsKeepASpriteUnstretched()
    {
        var random = new Random(3);
        ushort[] memory = RandomTileMemory(random);
        ushort[] palette = [.. RandomPalette(random).Select(color => (ushort)((color & 0x7fff) | 0x0421))];

        uint[] pixels = DrawStretched(memory, palette, [(40, 0), (200, 0), (200, 0), (40, 0)], flips: 3);

        const int last = StretchedSize - 1;
        Assert.Equal(StretchedPixel(memory, palette, 0, 0), pixels[40]);
        Assert.Equal(StretchedPixel(memory, palette, last, last), pixels[(last * 320) + 40 + last]);
    }

    /// <summary>VGA places centred sprites around the middle of 640 by 512 pixels.</summary>
    [Fact]
    public void CentredSpritesFollowThePictureSize()
    {
        var random = new Random(4);
        ushort[] memory = RandomTileMemory(random);
        ushort[] palette = [.. RandomPalette(random).Select(color => (ushort)((color & 0x7fff) | 0x0421))];
        var sprites = new ushort[4096];
        memory[0x7042] = 1;
        memory[0x707f] = 0x50;
        memory[0x702d] = 1;
        sprites[0] = 1;
        sprites[3] = 0x51;

        var pixels = new uint[640 * 480];
        new VideoRenderer(memory).Render(memory, palette, sprites, pixels, 640, 480);

        int[] drawn = [.. Enumerable.Range(0, pixels.Length).Where(index => pixels[index] != 0xff000000)];
        Assert.Equal(((248 * 640) + 312, (263 * 640) + 327), (drawn[0], drawn[^1]));
    }
}
