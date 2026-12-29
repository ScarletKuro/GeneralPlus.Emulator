// SPDX-License-Identifier: GPL-2.0-or-later
using System.Numerics;
using GeneralPlus.Core.Peripherals.Video;
using GeneralPlus.Testing;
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

    // A bitmap page (text control bit 0) on page 1, 2 bits per pixel, line tables at
    // 0x1000 (low words) and 0x1200 (high bytes), graphics read from a 128K-word RAM.
    private static uint[] RenderBitmap(ushort[] ram, ushort attributes, ushort control, ushort horizontal = 0,
        ushort vertical = 0)
    {
        var video = new VideoRenderer(ram);
        var memory = new ushort[0x9000];
        var palette = new ushort[4096];
        var pixels = new uint[320 * 240];
        memory[0x7010] = horizontal;
        memory[0x7011] = vertical;
        memory[0x7012] = attributes;
        memory[0x7013] = control;
        memory[0x7014] = 0x1000;
        memory[0x7015] = 0x1200;
        memory[0x707f] = 0x40;
        palette[0] = 0x8000;
        palette[1] = 0x7c00;
        video.Render(memory, palette, new ushort[4096], pixels, 320, 240);
        return pixels;
    }

    private static bool Red(uint[] pixels, int x, int y) => pixels[(y * 320) + x] == 0xffff0000u;

    // Every line of the screen is drawn, the last included.
    [Fact]
    public void BitmapPagesDrawEveryScreenLine()
    {
        var ram = new ushort[0x20000];
        Array.Fill(ram, (ushort)0x2000, 0x1000, 256);
        Array.Fill(ram, (ushort)0x5555, 0x2000, 32);

        uint[] pixels = RenderBitmap(ram, 0, 0x09);

        Assert.All(Enumerable.Range(0, 240), y => Assert.True(Red(pixels, 0, y), $"line {y}"));
    }

    // The high address byte comes from the attribute array by map line: scrolled by one
    // line, screen line 0 shows odd map line 1, whose high byte is the word's upper half.
    [Fact]
    public void BitmapLineHighBytesFollowTheMapLine()
    {
        var ram = new ushort[0x20000];
        Array.Fill(ram, (ushort)0x0100, 0x1200, 128);
        Array.Fill(ram, (ushort)0x5555, 0x10000, 32);

        uint[] pixels = RenderBitmap(ram, 0, 0x09, vertical: 1);

        Assert.True(Red(pixels, 0, 0));
        Assert.False(Red(pixels, 0, 1));
    }

    // A 512x512 page has 512 line-table entries: scrolled by 300 lines, screen line 0
    // shows map line 300 rather than wrapping to line 44.
    [Fact]
    public void DoubleHeightBitmapPagesHave512Lines()
    {
        var ram = new ushort[0x20000];
        ram[0x1000 + 300] = 0x2000;
        Array.Fill(ram, (ushort)0x5555, 0x2000, 32);

        uint[] pixels = RenderBitmap(ram, 0x4000, 0x09, vertical: 300);

        Assert.True(Red(pixels, 0, 0));
    }

    // With both horizontal size bits set in register mode (control bit 1) the PPU computes line n's address as n lines of
    // 320 pixels (vertical size bits 0) past the segment, without tables.
    [Fact]
    public void SpecialBitmapModeComputesLineAddresses()
    {
        var ram = new ushort[0x20000];
        Array.Fill(ram, (ushort)0x5555, 5 * 40, 40);

        uint[] pixels = RenderBitmap(ram, 0x30, 0x0b);

        Assert.False(Red(pixels, 0, 4));
        Assert.True(Red(pixels, 0, 5));
        Assert.True(Red(pixels, 319, 5));
        Assert.False(Red(pixels, 0, 6));
    }

    // Horizontal scroll moves the line: pixels 0-7 are set, so scrolled by 8 the first
    // column shows pixel 8, and the 512-pixel line wraps back to them at column 504.
    [Fact]
    public void BitmapPagesScrollHorizontally()
    {
        var ram = new ushort[0x20000];
        Array.Fill(ram, (ushort)0x2000, 0x1000, 256);
        ram[0x2000] = 0x5555;
        ram[0x2000 + 63] = 0x5555;

        uint[] unscrolled = RenderBitmap(ram, 0, 0x09);
        uint[] scrolled = RenderBitmap(ram, 0, 0x09, horizontal: 8);
        uint[] wrapped = RenderBitmap(ram, 0, 0x09, horizontal: 504);

        Assert.True(Red(unscrolled, 0, 0));
        Assert.False(Red(scrolled, 0, 0));
        Assert.True(Red(wrapped, 0, 0));
        Assert.True(Red(wrapped, 8, 0));
    }

    // 16-bit bitmap pixels (control bit 7) are RGB555, or RGB565 when the colour field is 1.
    [Theory]
    [InlineData(0, 0x7c00)]
    [InlineData(1, 0xf800)]
    public void HighColourBitmapPagesReadRgbPixels(int colorField, int red)
    {
        var ram = new ushort[0x20000];
        Array.Fill(ram, (ushort)0x2000, 0x1000, 256);
        Array.Fill(ram, (ushort)red, 0x2000, 320);

        uint[] pixels = RenderBitmap(ram, (ushort)colorField, 0x89);

        Assert.True(Red(pixels, 0, 0));
        Assert.True(Red(pixels, 319, 239));
    }

    // A panel mounted on its side: the controller scans 4x2 landscape pixels, n in
    // reading order, and the board turns them clockwise into the picture the player sees.
    [Theory]
    [InlineData(90, 2, 4, new[] { 4, 0, 5, 1, 6, 2, 7, 3 })]
    [InlineData(180, 4, 2, new[] { 7, 6, 5, 4, 3, 2, 1, 0 })]
    [InlineData(270, 2, 4, new[] { 3, 7, 2, 6, 1, 5, 0, 4 })]
    public void TheBoardTurnsASidewaysPanelUpright(int rotation, int width, int height, int[] expected)
    {
        uint[] Draw(int turn)
        {
            var machine = SyntheticMachine.Create();
            machine.DisplayRotation = turn;
            ushort[] memory = machine.Bus.Memory;
            memory[0x7051] = 1;
            memory[0x7055] = 3;
            memory[0x707f] = 0x40;
            memory[0x7013] = 0x89;
            memory[0x7014] = 0x1000;
            memory[0x7015] = 0x1100;
            memory[0x1000] = 0x2000;
            memory[0x1001] = 0x2004;
            for (int n = 0; n < 8; n++)
            {
                memory[0x2000 + n] = (ushort)((n + 1) << 10);
            }
            machine.Render();
            Assert.Equal((4, 2), (machine.PanelWidth, machine.PanelHeight));
            if (turn == rotation)
            {
                Assert.Equal((width, height), (machine.PixelWidth, machine.PixelHeight));
            }
            return machine.Pixels;
        }

        uint[] panel = Draw(0);
        uint[] turned = Draw(rotation);

        Assert.Equal(expected.Select(n => panel[n]), turned);
        Assert.Equal(8, panel.Distinct().Count());
    }

    // Sessions restore a checkpoint before configuring the board: turning the display
    // afterwards must keep the restored picture, which the board already turned.
    [Fact]
    public void TurningTheDisplayKeepsARestoredPicture()
    {
        var source = SyntheticMachine.Create();
        source.ConfigureDisplay(320, 240);
        source.DisplayRotation = 270;
        for (int i = 0; i < source.Pixels.Length; i++)
        {
            source.Pixels[i] = 0xff000000u | (uint)i;
        }
        var restored = SyntheticMachine.Create();

        Assert.True(restored.TryRestoreCheckpoint(source.CreateCheckpoint(), out _));
        restored.DisplayRotation = 270;

        Assert.Equal((240, 320), (restored.PixelWidth, restored.PixelHeight));
        Assert.Equal(source.Pixels, restored.Pixels);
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
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(3)]
    public void EverySpriteOfAFrameIsDrawnWhateverItsPriority(int priority)
    {
        var video = new VideoRenderer(GraphicsMemory.Create(_ => 0x5555));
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
            sprites[(index * 4) + 1] = (ushort)(index % 16 * 8);
            sprites[(index * 4) + 2] = (ushort)(index / 16 * 8);
            sprites[(index * 4) + 3] = (ushort)((spritePriority << 12) | ((index % 4) << 8));
        }

        video.Render(memory, palette, sprites, actual);
        // Sprites tile the screen eight pixels apart, in the four colours by turns.
        uint[] colors = [0xffff0000, 0xff00ff00, 0xff0000ff, 0xffffffff];
        for (int index = 0; index < expected.Length; index++)
        {
            expected[index] = colors[index % 128 / 8 % 4];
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
        var video = new VideoRenderer(GraphicsMemory.Create(_ => 0x5555));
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
        int start = 40 - ((size - 8) / 2);

        video.Render(memory, palette, sprites, pixels);

        for (int y = 0; y < 100; y++)
        {
            for (int x = 0; x < 100; x++)
            {
                bool inside = x >= start && x < start + size && y >= start && y < start + size;
                Assert.Equal(inside, pixels[(y * 128) + x] != 0xff000000u);
            }
        }
    }

    // Virtual 3D mode (P_PPU_Enable bit 9) uses the Y word's top bits as part of a
    // corner; both flip bits set use them as the zoom again.
    [Fact]
    public void VirtualThreeDSpritesZoomWithBothFlipBits()
    {
        var video = new VideoRenderer(GraphicsMemory.Create(_ => 0x5555));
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
        sprites[3] = 0x100c;
        // The sprite grows about its centre.
        const int start = 6;
        const int size = 16;

        video.Render(memory, palette, sprites, pixels);

        for (int y = 0; y < 40; y++)
        {
            for (int x = 0; x < 40; x++)
            {
                bool inside = x >= start && x < start + size && y >= start && y < start + size;
                Assert.Equal(inside, pixels[(y * 128) + x] != 0xff000000u);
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
        var video = new VideoRenderer(GraphicsMemory.Create(_ => 0x5555));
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
            Assert.Equal(line <= lastLine, pixels[(line * 320) + 110] != 0xff000000u);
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
        var video = new VideoRenderer(GraphicsMemory.Create(address => address is 32 or 33 ? (ushort)0x5555 : (ushort)0));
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
                if (pixels[(y * 320) + x] != 0xff000000u)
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

    // Every pixel of a turned, zoomed and mirrored sprite against the turn worked out for it
    // alone. The sprite's pixels hold their own column and row, five bits of each.
    [Theory]
    [InlineData(1, 32, 0, 32, 32)]
    [InlineData(7, 20, 4, 32, 32)]
    [InlineData(19, 36, 8, 32, 32)]
    [InlineData(37, 40, 12, 32, 32)]
    [InlineData(48, 32, 4, 32, 32)]
    [InlineData(63, 5, 0, 32, 32)]
    [InlineData(16, 32, 0, 64, 32)]
    [InlineData(48, 32, 4, 64, 32)]
    [InlineData(48, 0, 8, 16, 64)]
    [InlineData(8, 34, 0, 64, 8)]
    public void RotatedSpritesShowTheSourcePixelUnderEachPixel(int angle, int zoomCode, int flips, int width, int height)
    {
        // 8 bits per pixel, bytes swapped: rows differ in the top bits, columns in the low ones.
        static int Colour(int column, int row) => ((row & 3) << 6) | (column & 63);
        var video = new VideoRenderer(GraphicsMemory.Create(address =>
        {
            int row = (int)(address / (width / 2)) % height;
            int column = (int)(address % (width / 2)) * 2;
            return (ushort)(Colour(column, row) | (Colour(column + 1, row) << 8));
        }));
        var memory = new ushort[0x9000];
        var palette = new ushort[4096];
        var sprites = new ushort[4096];
        var pixels = new uint[320 * 240];
        for (int i = 0; i < 256; i++)
        {
            palette[i] = (ushort)(i + 1);
        }
        memory[0x7042] = 0xc3;
        sprites[0] = 1;
        sprites[1] = (ushort)((angle << 10) | 120);
        sprites[2] = (ushort)((zoomCode << 10) | 90);
        int size = (BitOperations.Log2((uint)width / 8) << 4) | (BitOperations.Log2((uint)height / 8) << 6);
        sprites[3] = (ushort)(0x1003 | size | flips);

        video.Render(memory, palette, sprites, pixels, 320, 240);

        int zoom = (zoomCode & 32) != 0 ? 32 + ((zoomCode & 31) * 8) : zoomCode == 0 ? 32 : zoomCode;
        int drawnWidth = width * zoom / 32;
        int drawnHeight = height * zoom / 32;
        double centreX = 120 - ((drawnWidth - width) / 2) + (drawnWidth / 2.0);
        double centreY = 90 - ((drawnHeight - height) / 2) + (drawnHeight / 2.0);
        double turn = angle * Math.PI / 32;
        int compared = 0;
        for (int y = 0; y < 240; y++)
        {
            for (int x = 0; x < 320; x++)
            {
                double dx = (x + 0.5 - centreX) * 32 / zoom;
                double dy = (y + 0.5 - centreY) * 32 / zoom;
                double column = (dx * Math.Cos(turn)) + (dy * Math.Sin(turn)) + (width / 2);
                double row = (dy * Math.Cos(turn)) - (dx * Math.Sin(turn)) + (height / 2);
                // On the edge between two source pixels either is right.
                if (Math.Abs(column - Math.Round(column)) < 0.001 || Math.Abs(row - Math.Round(row)) < 0.001)
                {
                    continue;
                }
                uint expected = 0xff000000u;
                if (column > 0 && column < width && row > 0 && row < height)
                {
                    int sourceColumn = (flips & 4) != 0 ? width - 1 - (int)column : (int)column;
                    int sourceRow = (flips & 8) != 0 ? height - 1 - (int)row : (int)row;
                    int colour = Colour(sourceColumn, sourceRow) + 1;
                    uint Expand(int value) => (uint)((value << 3) | (value >> 2));
                    expected |= (Expand((colour >> 5) & 31) << 8) | Expand(colour & 31);
                    compared++;
                }
                Assert.Equal(expected, pixels[(y * 320) + x]);
            }
        }
        Assert.True(compared > drawnWidth * drawnHeight / 2);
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
        var video = new VideoRenderer(GraphicsMemory.Create(_ => 0x5555));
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
                bool inside = x >= start && x < start + (2 * size) && y >= start && y < start + (2 * size);
                Assert.Equal(inside, pixels[(y * 320) + x] != 0xff000000u);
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
        var video = new VideoRenderer(GraphicsMemory.Create(address => address switch
        {
            >= TileMap and < TileMap + (64 * 64) => (ushort)((address - TileMap) / 64 < 32 ? 1 : 2),
            >= Graphics + 8 and < Graphics + 16 => 0x5555,
            >= Graphics + 16 and < Graphics + 24 => 0xaaaa,
            _ => 0,
        }));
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

        video.Render(memory, palette, sprites, pixels, 320, 240);

        Assert.Equal(0xffff0000u, pixels[(50 * 320) + 10]);
        Assert.Equal(0xff00ff00u, pixels[(200 * 320) + 10]);
    }

    // A page 512 pixels square whose left 240 columns hold tile 1 and the rest tile 2, at half
    // size both ways. A line movement of 80 puts map column 0 at the screen's left edge, so
    // the halves meet at column 120. Only the 240 screen lines have movement entries.
    [Fact]
    public void HorizontalCompressionScalesTheLineAboutItsMiddle()
    {
        uint[] pixels = RenderHalves(control: 0x7a, scale: 0x40, movement: 80);

        for (int y = 0; y < 240; y++)
        {
            Assert.Equal(0xffff0000u, pixels[y * 240]);
            Assert.Equal(0xffff0000u, pixels[(y * 240) + 119]);
            Assert.Equal(0xff00ff00u, pixels[(y * 240) + 120]);
            Assert.Equal(0xff00ff00u, pixels[(y * 240) + 239]);
        }
    }

    [Theory]
    [InlineData(0x7a, 0x80)]
    // Without the control bit the table has no effect.
    [InlineData(0x5a, 0x40)]
    public void FullScaleKeepsTheLine(ushort control, ushort scale)
    {
        uint[] pixels = RenderHalves(control, scale, movement: 80);

        Assert.Equal(0xffff0000u, pixels[159]);
        Assert.Equal(0xff00ff00u, pixels[160]);
    }

    // A page 512 pixels wide on a wider picture: it repeats from column 512. A scaled one
    // continues with its last column instead.
    [Theory]
    [InlineData(480)]
    [InlineData(640)]
    public void APageFillsAWidePicture(int width)
    {
        uint[] plain = RenderHalves(control: 0x5a, scale: 0x80, movement: 3, width);
        uint[] scaled = RenderHalves(control: 0x7a, scale: 0x80, movement: 3, width);

        for (int x = 0; x < width; x++)
        {
            Assert.Equal(x + 3 < 240 ? 0xffff0000u : 0xff00ff00u, scaled[x]);
            Assert.Equal((x + 3) % 512 < 240 ? 0xffff0000u : 0xff00ff00u, plain[x]);
        }
    }

    // At an eighth of its width the 512-pixel page ends 20 pixels left and 44 right of the
    // middle; its edges continue instead of the other half.
    [Fact]
    public void ANarrowedLineDoesNotRepeatThePage()
    {
        uint[] pixels = RenderHalves(control: 0x7a, scale: 0x10, movement: 0);

        for (int x = 0; x < 240; x++)
        {
            Assert.Equal(x < 170 ? 0xffff0000u : 0xff00ff00u, pixels[x]);
        }
    }

    private static uint[] RenderHalves(ushort control, ushort scale, ushort movement, int width = 240)
    {
        const uint TileMap = 0x1000;
        const uint Graphics = 0x4000;
        var video = new VideoRenderer(GraphicsMemory.Create(address => address switch
        {
            >= TileMap and < TileMap + (64 * 64) => (ushort)((address - TileMap) % 64 < 30 ? 1 : 2),
            >= Graphics + 8 and < Graphics + 16 => 0x5555,
            >= Graphics + 16 and < Graphics + 24 => 0xaaaa,
            _ => 0,
        }));
        var memory = new ushort[0x9000];
        var palette = new ushort[4096];
        var pixels = new uint[width * 240];
        memory[0x7012] = 0x4000;
        memory[0x7013] = control;
        memory[0x7014] = (ushort)TileMap;
        memory[0x7020] = (ushort)(Graphics / 64);
        memory[0x701c] = 0x40;
        Array.Fill(memory, movement, 0x7100, 240);
        Array.Fill(memory, scale, 0x7200, 240);
        palette[1] = 0x7c00;
        palette[2] = 0x03e0;

        video.Render(memory, palette, new ushort[4096], pixels, width, 240);
        return pixels;
    }

    // The SPG290 programming guide's pictures (9.9.1) of a road under a changing rate: the
    // screen lines where map lines 16, 40, 64, ... 232 (the ends of the road's stripes) first show.
    [Theory]
    [InlineData(0x00, 0x09, new[] { 63, 98, 123, 144, 162, 179, 194, 207, 220, 232 })]
    [InlineData(0x42, 0xf7, new[] { 8, 21, 34, 48, 64, 80, 99, 122, 149, 193 })]
    public void VerticalCompressionStepChangesTheRateOnEveryScreenLine(ushort rate, ushort step, int[] edges)
    {
        const uint TileMap = 0x1000;
        const uint Graphics = 0x4000;
        // Rows of 8-pixel tiles; those from map line 16 on alternate every 24 lines.
        var video = new VideoRenderer(GraphicsMemory.Create(address => address switch
        {
            >= TileMap and < TileMap + (64 * 32) => (ushort)(((((address - TileMap) / 64) + 1) / 3 % 2) + 1),
            >= Graphics + 8 and < Graphics + 16 => 0x5555,
            >= Graphics + 16 and < Graphics + 24 => 0xaaaa,
            _ => 0,
        }));
        var memory = new ushort[0x9000];
        var palette = new ushort[4096];
        var pixels = new uint[320 * 240];
        memory[0x7013] = 0x4a;
        memory[0x7014] = (ushort)TileMap;
        memory[0x7020] = (ushort)(Graphics / 64);
        memory[0x701c] = rate;
        memory[0x701e] = step;
        palette[1] = 0x7c00;
        palette[2] = 0x03e0;

        video.Render(memory, palette, new ushort[4096], pixels, 320, 240);

        int[] changes = Enumerable.Range(1, 239).Where(y => pixels[y * 320] != pixels[(y - 1) * 320]).ToArray();
        Assert.Equal(edges, changes.Take(edges.Length));
    }
}
