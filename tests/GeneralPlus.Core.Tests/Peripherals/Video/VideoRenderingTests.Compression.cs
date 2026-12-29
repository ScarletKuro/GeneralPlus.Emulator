// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Video;
using Xunit;

namespace GeneralPlus.Core.Tests.Peripherals.Video;

public sealed partial class VideoRenderingTests
{
    /// <summary>
    /// A 1024-pixel bitmap page in 256 colours whose column n has colour n modulo 251, on a page
    /// scaled to a part of its width around the middle of the line. The page is not repeated: its
    /// first and last column continue to the sides. In VGA the line's movement counts twice.
    /// </summary>
    [Theory]
    [InlineData(320, 128, 0, 0)]
    [InlineData(320, 64, 0, 0)]
    [InlineData(320, 64, 352, 0)]
    [InlineData(320, 64, 0, 80)]
    [InlineData(320, 200, 352, -30)]
    [InlineData(640, 64, 352, 80)]
    [InlineData(640, 128, 0, 0)]
    [InlineData(320, 13, 352, 0)]
    [InlineData(640, 13, 352, 0)]
    public void ACompressedBitmapLineScalesBeforeThePageScroll(int width, int scale, int scroll, int movement)
    {
        const int colors = 251;
        const int columns = 1024;
        const uint bitmap = 0x20000;
        const int line = 32;
        int height = width * 3 / 4;
        bool vga = width == 640;
        var memory = new ushort[0x80000];
        var palette = new ushort[4096];
        for (int index = 0; index < colors; index++)
        {
            palette[index] = (ushort)(index + 1);
        }
        for (int column = 0; column < columns; column += 2)
        {
            memory[bitmap + (column / 2)] = (ushort)((column % colors) | (((column + 1) % colors) << 8));
        }
        memory[0x707f] = (ushort)(0x41 | (vga ? 0x10 : 0));
        // An enabled bitmap with line movement and compression, whose line table is all zero.
        memory[0x7010] = (ushort)scroll;
        memory[0x7012] = 0x8033;
        memory[0x7013] = 0x0039;
        memory[0x7014] = 0x1000;
        memory[0x702b] = (ushort)(bitmap >> 16);
        // The per-line tables have an entry for every two lines in VGA.
        int entry = vga ? line / 2 : line;
        memory[0x7100 + entry] = (ushort)movement;
        memory[0x7200 + entry] = (ushort)scale;

        var pixels = new uint[width * height];
        new VideoRenderer(memory).Render(memory, palette, new ushort[4096], pixels, width, height, extendedPages: true);

        for (int x = 0; x < width; x++)
        {
            double position = (vga ? (x / 2.0) + (2 * movement) : x + movement) - 160;
            int column = Math.Clamp(160 + scroll + (int)Math.Floor(position * 128 / scale), 0, columns - 1);
            uint expected = ExpectedColor(palette[column % colors], blend: false, 32);
            Assert.True(pixels[(line * width) + x] == expected,
                $"Column {x}: {pixels[(line * width) + x]:x8}, expected {expected:x8}.");
        }
    }

    /// <summary>A line whose words continue at the start of memory looks like one in the middle.</summary>
    [Fact]
    public void ACompressedLineContinuesPastTheEndOfMemory()
    {
        const int width = 320;
        const int height = 240;
        const int size = 0x80000;
        const int columns = 1024;
        Assert.Equal(Draw(0x20000), Draw(size - 100));

        static uint[] Draw(int bitmap)
        {
            var random = new Random(3);
            ushort[] palette = RandomPalette(random);
            var memory = new ushort[size];
            for (int word = 0; word < columns / 2; word++)
            {
                memory[(bitmap + word) % size] = (ushort)random.Next(0x10000);
            }
            memory[0x707f] = 0x41;
            memory[0x7012] = 0x8033;
            memory[0x7013] = 0x0029;
            memory[0x7014] = 0x1000;
            // The table with the lines' upper address bits, clear of the wrapped picture.
            memory[0x7015] = 0x1800;
            memory[0x7010] = 352;
            memory[0x702b] = (ushort)(bitmap >> 16);
            memory[0x7020] = (ushort)bitmap;
            memory.AsSpan(0x7200, height).Fill(100);
            var pixels = new uint[width * height];
            new VideoRenderer(memory).Render(memory, palette, new ushort[4096], pixels, width, height, extendedPages: true);
            Assert.True(pixels.Distinct().Count() > 50);
            return pixels[..width];
        }
    }
}
