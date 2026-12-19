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
    // The internal display shows what the TFT controller scans: lines and columns less
    // one in 0x7051 and 0x7055, narrowed to the PPU's free size (0x70db, 0x70dc) when set.
    // Until the game programs the controller, the configured size stays.
    [Theory]
    [InlineData(0, 0, 0, 0, 128, 128)]
    [InlineData(0xef, 0x13f, 0, 0, 320, 240)]
    [InlineData(0x117, 0xef, 0x118, 0xf0, 240, 280)]
    [InlineData(0x80, 0x80, 0x80, 0x80, 128, 128)]
    public void TheInternalDisplayTakesItsSizeFromTheTftController(int lines, int columns, int freeHeight,
        int freeWidth, int width, int height)
    {
        var machine = SyntheticMachine.Create();
        machine.ConfigureDisplay(128, 128);
        machine.Bus.Memory[0x7051] = (ushort)lines;
        machine.Bus.Memory[0x7055] = (ushort)columns;
        machine.Bus.Memory[0x70db] = (ushort)freeHeight;
        machine.Bus.Memory[0x70dc] = (ushort)freeWidth;

        machine.Render();

        Assert.Equal((width, height), (machine.PixelWidth, machine.PixelHeight));
        Assert.Equal(width * height, machine.Pixels.Length);
    }

    [Fact]
    public void AnExternalLcdKeepsItsPanelSize()
    {
        var machine = SyntheticMachine.Create();
        machine.ConfigureDisplay(320, 240, externalLcd: true);
        machine.Bus.Memory[0x7051] = 0x7f;
        machine.Bus.Memory[0x7055] = 0x7f;

        machine.Render();

        Assert.Equal((320, 240), (machine.PixelWidth, machine.PixelHeight));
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

    // Zoomed sprites have 10-bit coordinates and wrap at 1024 lines. A 32x32
    // sprite at 2x in top-left mode grows 16 lines each way: placed at Y 550 it
    // covers 534-597 and stays off a 240-line screen; at 1000 it covers 984-1047
    // and wraps onto lines 0-23.
    [Theory]
    [InlineData(550, -1)]
    [InlineData(1000, 23)]
    public void ZoomedSpritesWrapInATenBitCoordinateSpace(int y, int lastLine)
    {
        var video = new VideoRenderer(_ => 0x5555);
        var memory = new ushort[0x9000];
        var palette = new ushort[4096];
        var sprites = new ushort[4096];
        var pixels = new uint[320 * 240];
        memory[0x7042] = 0x83;
        palette[1] = 0x7c00;
        sprites[0] = 1;
        sprites[1] = 100;
        sprites[2] = (ushort)((36 << 10) | y);
        sprites[3] = 0xa0;

        video.Render(memory, palette, sprites, pixels, 320, 240);

        for (int line = 0; line < 240; line++)
        {
            Assert.Equal(line <= lastLine, pixels[line * 320 + 110] != 0xff000000u);
        }
    }

    // A 16x16 sprite whose top row is set, turned by the level in the top six bits of
    // the X word: clockwise in 5.625 degree steps about its centre, so a quarter turn
    // moves that row to the right edge.
    [Theory]
    [InlineData(0, "top")]
    [InlineData(16, "right")]
    [InlineData(32, "bottom")]
    [InlineData(48, "left")]
    public void RotatedSpritesTurnClockwiseAboutTheirCentre(int angle, string edge)
    {
        var video = new VideoRenderer(address => address is 32 or 33 ? (ushort)0x5555 : (ushort)0);
        var memory = new ushort[0x9000];
        var palette = new ushort[4096];
        var sprites = new ushort[4096];
        var pixels = new uint[320 * 240];
        memory[0x7042] = 0x43;
        palette[1] = 0x7c00;
        sprites[0] = 1;
        sprites[1] = (ushort)((angle << 10) | 100);
        sprites[2] = 100;
        sprites[3] = 0x1050;

        video.Render(memory, palette, sprites, pixels, 320, 240);

        var lit = new List<(int X, int Y)>();
        for (int y = 0; y < 240; y++)
        {
            for (int x = 0; x < 320; x++)
            {
                if (pixels[y * 320 + x] != 0xff000000u)
                {
                    lit.Add((x - 100, y - 100));
                }
            }
        }
        Assert.Equal(16, lit.Count);
        Assert.All(lit, point => Assert.True(edge switch
        {
            "top" => point.Y == 0,
            "right" => point.X == 15,
            "bottom" => point.Y == 15,
            _ => point.X == 0,
        }, $"pixel {point} is not on the {edge} edge"));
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

    // A double-height page (attribute bit 14) has 512 map lines. Compressed to two
    // map lines per screen line, screen line 200 shows map line 400, in the lower
    // half: map lines 0-255 hold tile 1 (colour 1) and 256-511 tile 2 (colour 2).
    [Fact]
    public void VerticalCompressionReachesTheLowerHalfOfADoubleHeightPage()
    {
        const uint TileMap = 0x1000;
        const uint Graphics = 0x4000;
        var video = new VideoRenderer(address => address switch
        {
            >= TileMap and < TileMap + 64 * 64 => (ushort)((address - TileMap) / 64 < 32 ? 1 : 2),
            >= Graphics + 8 and < Graphics + 16 => 0x5555,
            >= Graphics + 16 and < Graphics + 24 => 0xaaaa,
            _ => 0,
        });
        var memory = new ushort[0x9000];
        var palette = new ushort[4096];
        var sprites = new ushort[4096];
        var pixels = new uint[320 * 240];
        memory[0x7012] = 0x4000;
        memory[0x7013] = 0x4a;
        memory[0x7014] = (ushort)TileMap;
        memory[0x7020] = (ushort)(Graphics / 64);
        memory[0x701c] = 0x40;
        palette[1] = 0x7c00;
        palette[2] = 0x03e0;
        uint[] colours = new uint[3];
        video.ConvertColors(palette.AsSpan(0, 3), colours);

        video.Render(memory, palette, sprites, pixels, 320, 240);

        Assert.Equal(colours[1] | 0xff000000u, pixels[50 * 320 + 10]);
        Assert.Equal(colours[2] | 0xff000000u, pixels[200 * 320 + 10]);
    }
}
