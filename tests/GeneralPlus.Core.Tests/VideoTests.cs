// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Video;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class VideoTests
{
    [Fact]
    public void RendererFillsTheEntireWideDisplay()
    {
        var machine = SyntheticMachine.Create();
        machine.ConfigureDisplay(320, 240);
        Array.Fill(machine.Pixels, 0x12345678u);

        machine.Render();

        Assert.Equal(320 * 240, machine.Pixels.Length);
        Assert.True(machine.Pixels.All(pixel => pixel == 0xff000000u));
    }
    [Theory]
    [InlineData(0x7c00, 0xff0000u)]
    [InlineData(0x03e0, 0x00ff00u)]
    [InlineData(0x001f, 0x0000ffu)]
    [InlineData(0x7fff, 0xffffffu)]
    [InlineData(0xfc00, 0u)]
    public void Rgb555ConversionExpandsChannelsAndHonorsTransparency(int color, uint expected)
    {
        var video = new VideoRenderer(_ => 0);
        ushort[] input = [(ushort)color];
        var output = new uint[1];

        video.ConvertColors(input, output);

        Assert.Equal(expected, output[0]);
    }

    [Fact]
    public void FadeSubtractsFromChannelsWithoutUnderflow()
    {
        var video = new VideoRenderer(_ => 0);
        video.SetFade(31);
        ushort[] input = [0x7c00];
        var output = new uint[1];

        video.ConvertColors(input, output);

        Assert.Equal(0xe00000u, output[0]);
    }

    [Fact]
    public void ColorEffectsStayLocalAcrossRenderersAndReset()
    {
        var first = new VideoRenderer(_ => 0);
        var second = new VideoRenderer(_ => 0);
        ushort[] input = [0x7c00];
        var output = new uint[1];

        first.SetFade(31);
        first.ConvertColors(input, output);
        Assert.Equal(0xe00000u, output[0]);

        second.ConvertColors(input, output);
        Assert.Equal(0xff0000u, output[0]);

        first.Reset();
        first.ConvertColors(input, output);
        Assert.Equal(0xff0000u, output[0]);

        first.SetSaturation(255);
        first.ConvertColors(input, output);
        Assert.Equal(0x4c4c4cu, output[0]);

        second.ConvertColors(input, output);
        Assert.Equal(0xff0000u, output[0]);

        first.SetSaturation(0x120);
        first.ConvertColors(input, output);
        Assert.Equal(0xff0000u, output[0]);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(3)]
    public void FullSpriteFrameMatchesScanlineDrawing(int priority)
    {
        var video = new VideoRenderer(_ => 0x5555);
        var memory = new ushort[0x9000];
        var palette = new ushort[4096];
        var sprites = new ushort[4096];
        var actual = new uint[128 * 128];
        var expected = new uint[actual.Length];
        memory[0x7042] = 3;
        palette[1] = 0x7c00;
        palette[17] = 0x03e0;
        palette[33] = 0x001f;
        palette[49] = 0x7fff;
        for (int index = 0; index < 256; index++)
        {
            int spritePriority = priority < 0 ? index % 4 : priority;
            sprites[index * 4] = 1;
            sprites[index * 4 + 1] = (ushort)(index % 16 * 8);
            sprites[index * 4 + 2] = (ushort)(index / 16 * 8);
            sprites[index * 4 + 3] = (ushort)((spritePriority << 12) | ((index % 4) << 8));
        }

        video.Render(memory, palette, sprites, actual);
        var clip = new ClipRectangle(0, 127, 0, 127);
        for (uint y = 0; y < 128; y++)
        {
            video.BeginLine(clip);
            for (int layer = 0; layer < 4; layer++)
            {
                video.DrawSprites(false, 1, 0, false, y, layer, 0, palette, sprites);
            }
            video.ApplyPalette(expected.AsSpan((int)y * 128, 128), clip);
        }
        for (int index = 0; index < expected.Length; index++)
        {
            expected[index] |= 0xff000000;
        }
        Assert.Equal(expected, actual);
        Assert.DoesNotContain(0xff000000u, actual);

        Array.Clear(sprites);
        video.Render(memory, palette, sprites, actual);
        Assert.All(actual, pixel => Assert.Equal(0xff000000u, pixel));
    }

    // An 8x8 sprite at (40, 40): sprite control bit 7 enables zoom, and the Y
    // word's top six bits then hold it: 36 draws at twice the size, 44 at four
    // times, 0 at full size, 63 at 8.75 times (the datasheet maximum), 16 at
    // half, 31 at 31/32 and 1 at 1/32 (at least a pixel). Zoom scales about
    // the sprite's centre.
    [Theory]
    [InlineData(0x83, 36, 16)]
    [InlineData(0x83, 44, 32)]
    [InlineData(0x83, 0, 8)]
    [InlineData(0x83, 63, 70)]
    [InlineData(0x83, 16, 4)]
    [InlineData(0x83, 31, 7)]
    [InlineData(0x83, 1, 1)]
    [InlineData(0x03, 36, 8)]
    public void ZoomedSpritesDrawAtTheirZoomedSize(int control, int zoom, int size)
    {
        var video = new VideoRenderer(_ => 0x5555);
        var memory = new ushort[0x9000];
        var palette = new ushort[4096];
        var sprites = new ushort[4096];
        var pixels = new uint[128 * 128];
        memory[0x7042] = (ushort)control;
        palette[1] = 0x7c00;
        sprites[0] = 1;
        sprites[1] = 40;
        // Without zoom the high bits are part of Y, masked to the same line.
        sprites[2] = (ushort)((zoom << 10) | 40);
        sprites[3] = 0x1000;
        int start = 40 - (size - 8) / 2;

        video.Render(memory, palette, sprites, pixels);

        for (int y = 0; y < 100; y++)
        {
            for (int x = 0; x < 100; x++)
            {
                bool inside = x >= start && x < start + size && y >= start && y < start + size;
                Assert.Equal(inside, pixels[y * 128 + x] != 0xff000000u);
            }
        }
    }

    // Virtual 3D mode (P_PPU_Enable bit 9) uses the Y word's top bits as a
    // corner coordinate; both flip bits set use them as the zoom again.
    [Theory]
    [InlineData(0x0000, 8)]
    [InlineData(0x000c, 16)]
    public void VirtualThreeDSpritesZoomOnlyWithBothFlipBits(int flip, int size)
    {
        var video = new VideoRenderer(_ => 0x5555);
        var memory = new ushort[0x9000];
        var palette = new ushort[4096];
        var sprites = new ushort[4096];
        var pixels = new uint[128 * 128];
        memory[0x7042] = 0x83;
        memory[0x707f] = 0x0200;
        palette[1] = 0x7c00;
        sprites[0] = 1;
        sprites[1] = 10;
        sprites[2] = (ushort)((36 << 10) | 10);
        sprites[3] = (ushort)(0x1000 | flip);
        // Zoomed, the sprite grows about its centre.
        int start = size == 8 ? 10 : 6;

        video.Render(memory, palette, sprites, pixels);

        for (int y = 0; y < 40; y++)
        {
            for (int x = 0; x < 40; x++)
            {
                bool inside = x >= start && x < start + size && y >= start && y < start + size;
                Assert.Equal(inside, pixels[y * 128 + x] != 0xff000000u);
            }
        }
    }

    // A 64x64 sprite at 8.75 times is 560 lines, more than the 512-line
    // coordinate space. Placed at 248 it starts on line 0, as it grows by
    // 248 lines each way (rotation on keeps the exact centre): line 10
    // carries rows 10 and 522, and the later wins.
    [Fact]
    public void SpritesZoomedTallerThanTheCoordinateSpaceDrawEveryWrappedRow()
    {
        // Tile 1 of 64x64 at 2 bits per pixel: eight words per row from word 512.
        var video = new VideoRenderer(address => address >= 512 + 8 * 32 ? (ushort)0xaaaa : (ushort)0x5555);
        var memory = new ushort[0x9000];
        var palette = new ushort[4096];
        var sprites = new ushort[4096];
        var pixels = new uint[128 * 128];
        memory[0x7042] = 0xc3;
        palette[1] = 0x7c00;
        palette[2] = 0x03e0;
        sprites[0] = 1;
        sprites[1] = 248;
        sprites[2] = (63 << 10) | 248;
        sprites[3] = 0x10f0;

        video.Render(memory, palette, sprites, pixels);

        uint first = pixels[100 * 128 + 5];
        uint second = pixels[10 * 128 + 5];
        Assert.NotEqual(0xff000000u, first);
        Assert.NotEqual(0xff000000u, second);
        // Line 100 shows source row 11 (colour 1); line 10 ends on source row 59 (colour 2).
        Assert.NotEqual(first, second);
    }

    // A 64x64 sprite at (100, 100), zoomed to 2x: with rotation off it scales
    // about a point 5/8 across (40 pixels up and left), with rotation on about
    // its centre (32); a 32x32 sprite scales about its centre either way.
    [Theory]
    [InlineData(0x83, 64, 60)]
    [InlineData(0xc3, 64, 68)]
    [InlineData(0x83, 32, 84)]
    public void ZoomWithoutRotationScales64PixelSpritesAboutFiveEighths(int control, int size, int start)
    {
        var video = new VideoRenderer(_ => 0x5555);
        var memory = new ushort[0x9000];
        var palette = new ushort[4096];
        var sprites = new ushort[4096];
        var pixels = new uint[320 * 256];
        memory[0x7042] = (ushort)control;
        palette[1] = 0x7c00;
        int sizeBits = size == 64 ? 3 : 2;
        sprites[0] = 1;
        sprites[1] = 100;
        sprites[2] = (36 << 10) | 100;
        sprites[3] = (ushort)(0x1000 | (sizeBits << 6) | (sizeBits << 4));

        video.Render(memory, palette, sprites, pixels, 320, 256);

        for (int y = 0; y < 256; y++)
        {
            for (int x = 0; x < 320; x++)
            {
                bool inside = x >= start && x < start + 2 * size && y >= start && y < start + 2 * size;
                Assert.Equal(inside, pixels[y * 320 + x] != 0xff000000u);
            }
        }
    }
}
