// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Video;
using Xunit;

namespace GeneralPlus.Core.Tests.Peripherals.Video;

public sealed partial class VideoRenderingTests
{
    // Page size code (attribute bits 14-15 and bit 0 of the high attribute word),
    // tile size bits, then the page and tile size they select.
    [Theory]
    [InlineData(0, 0, 512, 256, 8)]
    [InlineData(1, 1, 512, 512, 16)]
    [InlineData(2, 2, 1024, 512, 32)]
    [InlineData(3, 3, 1024, 1024, 64)]
    [InlineData(4, 0, 2048, 1024, 32)]
    [InlineData(5, 0, 2048, 2048, 32)]
    [InlineData(5, 1, 2048, 2048, 64)]
    [InlineData(6, 2, 4096, 2048, 128)]
    [InlineData(7, 3, 4096, 4096, 256)]
    public void AttributeWordsSelectThePageAndTileSize(int pageSize, int tileSize, int width, int height, int tile)
    {
        for (int layer = 0; layer < 4; layer++)
        {
            int columns = width / tile;
            int rows = height / tile;
            const int Map = 0x9000;
            var memory = new ushort[Map + 0x10000 + 2 * tile * tile / 2];
            int graphics = Map + 0x10000;
            // Tile 0 is color 1; tile 1, in the last column of the last row, is color 2.
            Array.Fill(memory, (ushort)0x0101, graphics, tile * tile / 2);
            Array.Fill(memory, (ushort)0x0202, graphics + tile * tile / 2, tile * tile / 2);
            memory[Map + columns * rows - 1] = 1;

            int registers = ((int[])[0x7012, 0x7018, 0x7004, 0x700c])[layer];
            int scroll = ((int[])[0x7010, 0x7016, 0x7000, 0x7008])[layer];
            memory[registers] = (ushort)(3 | (tileSize << 4) | (tileSize << 6) | ((pageSize & 3) << 14));
            memory[0x70b0 + layer] = (ushort)(pageSize >> 2);
            memory[registers + 1] = 0x000a;
            memory[registers + 2] = Map;
            memory[((int[])[0x7020, 0x7021, 0x7023, 0x7024])[layer]] = (ushort)(graphics & 0xffff);
            memory[((int[])[0x702b, 0x702c, 0x702e, 0x702f])[layer]] = (ushort)(graphics >> 16);
            memory[0x707f] = 0x40;
            // One pixel of the last tile is left, then the page wraps to tile 0.
            memory[scroll] = (ushort)(width - 1);
            memory[scroll + 1] = (ushort)(height - 1);
            var colors = new ushort[4096];
            colors[1] = 4;
            colors[2] = 8;
            var pixels = new uint[320 * 240];

            new VideoRenderer(address => memory[address]).Render(memory, colors, new ushort[4096], pixels, 320, 240, extendedPages: true);

            Assert.Equal(0xff000042, pixels[0]);
            Assert.Equal(0xff000021, pixels[1]);
            Assert.Equal(0xff000021, pixels[319]);
            Assert.Equal(0xff000021, pixels[320]);
        }
    }

    [Fact]
    public void HighAttributeRegistersNeedTheExtendedPages()
    {
        ushort[] memory = PaletteMemory(0x01);
        memory[0x702b] = 1;
        memory[0x7012] = 3;
        memory[0x7013] = 0x0a;
        memory[0x7014] = 0x100;
        memory[0x100] = 1;
        var colors = new ushort[4096];
        colors[5] = 4;
        colors[6] = 8;
        // The first word of 8x8 tile 1 lies inside a 32x32 tile 0.
        memory[(int)Graphics + 32] = 0x0606;
        var plain = new uint[320 * 240];
        var ignored = new uint[320 * 240];
        var renderer = new VideoRenderer(address => memory[address]);

        renderer.Render(memory, colors, new ushort[4096], plain, 320, 240);
        memory[0x70b0] = 1;
        renderer.Render(memory, colors, new ushort[4096], ignored, 320, 240);

        Assert.Equal(0xff000042, plain[0]);
        Assert.Equal(plain, ignored);
    }
}
