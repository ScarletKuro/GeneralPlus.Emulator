// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Video;
using Xunit;

namespace GeneralPlus.Core.Tests.Peripherals.Video;

public sealed partial class VideoRenderingTests
{
    // Every mosaic level and flip, at full size, zoomed to twice the size and turned by half a
    // circle, against each pixel looked up on its own.
    [Theory]
    [InlineData(0, 0)]
    [InlineData(36, 0)]
    [InlineData(0, 32)]
    public void MosaicDrawsBlocksOfOneColor(int zoomCode, int angle)
    {
        const int size = 32;
        const int left = 40;
        const int top = 24;
        int scale = zoomCode == 36 ? 2 : 1;
        var random = new Random(1);
        for (int variant = 0; variant < 32; variant++)
        {
            int level = variant & 3;
            int flips = (variant >> 2) & 3;
            bool enabled = (variant & 16) != 0;
            ushort[] memory = RandomTileMemory(random);
            ushort[] palette = RandomPalette(random);
            var sprites = new ushort[4096];
            // Coordinates from the top left, rotation and zoom enabled.
            memory[0x7042] = (ushort)(0xc3 | (enabled ? 0x20 : 0));
            memory[0x707f] = 0x40;
            memory[0x702d] = 1;
            sprites[0] = 1;
            sprites[1] = (ushort)(left | (angle << 10));
            sprites[2] = (ushort)(top | (zoomCode << 10));
            // 32 by 32 pixels in 16 colours.
            sprites[3] = (ushort)(0xa1 | (flips << 2));
            sprites[0x400] = (ushort)(level << 14);

            var pixels = new uint[320 * 128];
            new VideoRenderer(memory).Render(memory, palette, sprites, pixels, 320, 128);

            int block = enabled ? 1 << level : 1;
            int drawn = size * scale;
            for (int y = 0; y < drawn; y++)
            {
                for (int x = 0; x < drawn; x++)
                {
                    int column = x / scale;
                    int row = y / scale;
                    if ((flips & 1) != 0 != (angle != 0))
                    {
                        column = size - 1 - column;
                    }
                    if ((flips & 2) != 0 != (angle != 0))
                    {
                        row = size - 1 - row;
                    }
                    int source = PackedPixel(memory, TileGraphics + (uint)(8 * (size + (row / block * block))),
                        column / block * block, 4);
                    uint expected = ExpectedColor(palette[source], blend: false, 32);
                    // Zoom keeps the sprite's centre in place.
                    int screenX = left - ((drawn - size) / 2) + x;
                    int screenY = top - ((drawn - size) / 2) + y;
                    Assert.True(pixels[(screenY * 320) + screenX] == expected,
                        $"Variant {variant}, column {x}, line {y}: {pixels[(screenY * 320) + screenX]:x8}, expected {expected:x8}.");
                }
            }
        }
    }

    // The second tile's attributes, in the same word, must not reach the picture.
    [Fact]
    public void WallpaperGivesEveryTileTheFirstTilesAttributes()
    {
        var memory = new ushort[0x80000];
        memory.AsSpan((int)TileGraphics).Fill(0x1111);
        memory[0x7012] = 1;
        // Enabled, wallpaper, attributes from the array.
        memory[0x7013] = 0x000c;
        memory[0x7014] = (ushort)TileMapStart;
        memory[0x7015] = 0x5000;
        memory[0x702b] = 1;
        memory[0x707f] = 0x40;
        memory[TileMapStart] = 1;
        memory[0x5000] = 0x0201;
        var palette = new ushort[4096];
        palette[0x11] = 0x7c00;
        palette[0x21] = 0x03e0;

        var pixels = new uint[320 * 32];
        new VideoRenderer(memory).Render(memory, palette, new ushort[4096], pixels, 320, 32);

        uint expected = ExpectedColor(0x7c00, blend: false, 32);
        Assert.All(pixels, pixel => Assert.Equal(expected, pixel));
    }

    [Fact]
    public void WallpaperRepeatsABitmapsFirstLine()
    {
        var memory = new ushort[0x80000];
        var random = new Random(1);
        // Lines of 320 colours one after another, scrolled down by 5.
        for (int i = 0; i < 320 * 16; i++)
        {
            memory[TileGraphics + i] = (ushort)random.Next(0x8000);
        }
        memory[0x7011] = 5;
        memory[0x7012] = 0x0030;
        // Enabled bitmap of colours, wallpaper.
        memory[0x7013] = 0x008d;
        memory[0x702b] = 1;
        memory[0x707f] = 0x40;

        var pixels = new uint[320 * 8];
        new VideoRenderer(memory).Render(memory, new ushort[4096], new ushort[4096], pixels, 320, 8);

        for (int i = 0; i < pixels.Length; i++)
        {
            Assert.Equal(ExpectedColor(memory[TileGraphics + (i % 320)], blend: false, 32), pixels[i]);
        }
    }
}
