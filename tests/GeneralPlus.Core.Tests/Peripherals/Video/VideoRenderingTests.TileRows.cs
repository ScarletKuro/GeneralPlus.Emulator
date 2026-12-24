// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Video;
using Xunit;

namespace GeneralPlus.Core.Tests.Peripherals.Video;

public sealed partial class VideoRenderingTests
{
    private const uint TileGraphics = 0x10000;
    private const uint TileMapStart = 0x4000;

    // Every depth, tile width, flip and blend at scrolls that cut tiles at both
    // screen edges, against each pixel looked up on its own.
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(8)]
    public void TileRowsMatchTheirPixelsLookedUpOneByOne(int bitsPerPixel)
    {
        var random = new Random(bitsPerPixel);
        for (int variant = 0; variant < 64; variant++)
        {
            ushort[] memory = RandomTileMemory(random);
            ushort[] palette = RandomPalette(random);
            int widthCode = variant & 3;
            bool flipX = (variant & 4) != 0;
            bool flipY = (variant & 8) != 0;
            bool blend = (variant & 16) != 0;
            int scrollX = random.Next(512);
            int paletteField = random.Next(16);
            memory[0x7010] = (ushort)scrollX;
            memory[0x7012] = (ushort)((bitsPerPixel / 2 - 1) | (flipX ? 4 : 0) | (flipY ? 8 : 0)
                | (widthCode << 4) | (paletteField << 8));
            // Enabled, with one set of attributes for all its tiles.
            memory[0x7013] = (ushort)(0x000a | (blend ? 0x100 : 0));
            memory[0x7014] = (ushort)TileMapStart;
            memory[0x702a] = (ushort)(variant >> 5);
            memory[0x707f] = 0x40;
            memory[0x702b] = 1;

            var pixels = new uint[320 * 16];
            new VideoRenderer(memory).Render(memory, palette, new ushort[4096], pixels, 320, 16);

            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 320; x++)
                {
                    int color = TilePixel(memory, palette, x + scrollX, y, 8 << widthCode, bitsPerPixel, flipX, flipY,
                        paletteField);
                    uint expected = ExpectedColor(color, blend, 8 * (1 + (variant >> 5)));
                    Assert.True(pixels[y * 320 + x] == expected,
                        $"Variant {variant}, column {x}, line {y}: {pixels[y * 320 + x]:x8}, expected {expected:x8}.");
                }
            }
        }
    }

    // A sprite's row wraps around the 512-column coordinate space and is cut at the screen's edges.
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(8)]
    public void SpriteRowsMatchTheirPixelsLookedUpOneByOne(int bitsPerPixel)
    {
        var random = new Random(bitsPerPixel);
        foreach (int left in new[] { 0, 1, 100, 256, 290, 319, 480, 505 })
        {
            for (int flips = 0; flips < 4; flips++)
            {
                ushort[] memory = RandomTileMemory(random);
                ushort[] palette = RandomPalette(random);
                var sprites = new ushort[4096];
                memory[0x7042] = 3;
                memory[0x707f] = 0x40;
                memory[0x702d] = 1;
                sprites[0] = 1;
                sprites[1] = (ushort)left;
                // 32 pixels wide and 8 high.
                sprites[3] = (ushort)((bitsPerPixel / 2 - 1) | (flips << 2) | 0x20);

                var pixels = new uint[320 * 8];
                new VideoRenderer(memory).Render(memory, palette, sprites, pixels, 320, 8);

                int wordsPerRow = bitsPerPixel * 32 / 16;
                for (int y = 0; y < 8; y++)
                {
                    int row = (flips & 2) != 0 ? 7 - y : y;
                    for (int x = 0; x < 320; x++)
                    {
                        int column = (x - left) & 511;
                        int color = 0x8000;
                        if (column < 32)
                        {
                            int source = (flips & 1) != 0 ? 31 - column : column;
                            color = palette[PackedPixel(memory, TileGraphics + (uint)(wordsPerRow * (8 + row)), source, bitsPerPixel)];
                        }
                        uint expected = ExpectedColor(color, blend: false, 32);
                        Assert.True(pixels[y * 320 + x] == expected,
                            $"Left {left}, flips {flips}, column {x}, line {y}: {pixels[y * 320 + x]:x8}, expected {expected:x8}.");
                    }
                }
            }
        }
    }

    private static ushort[] RandomTileMemory(Random random)
    {
        var memory = new ushort[0x80000];
        for (int address = 0; address < 0x1000; address++)
        {
            memory[TileMapStart + address] = (ushort)random.Next(1, 32);
        }
        for (uint address = TileGraphics; address < memory.Length; address++)
        {
            // A third of the words are blank, as around a drawn shape.
            memory[address] = (ushort)(random.Next(3) == 0 ? 0 : random.Next(0x10000));
        }
        return memory;
    }

    private static ushort[] RandomPalette(Random random)
    {
        var palette = new ushort[4096];
        for (int index = 0; index < palette.Length; index++)
        {
            palette[index] = (ushort)random.Next(0x10000);
        }
        return palette;
    }

    private static int TilePixel(ushort[] memory, ushort[] palette, int mapColumn, int line, int tileWidth,
        int bitsPerPixel, bool flipX, bool flipY, int paletteField)
    {
        const int TileHeight = 8;
        mapColumn &= 511;
        int tilesPerRow = 512 / tileWidth;
        int tile = memory[TileMapStart + mapColumn / tileWidth + line / TileHeight * tilesPerRow];
        int column = mapColumn % tileWidth;
        int row = line % TileHeight;
        if (flipX)
        {
            column = tileWidth - 1 - column;
        }
        if (flipY)
        {
            row = TileHeight - 1 - row;
        }
        int wordsPerRow = bitsPerPixel * tileWidth / 16;
        uint address = TileGraphics + (uint)(wordsPerRow * (TileHeight * tile + row));
        int offset = (paletteField << 4) & -(1 << bitsPerPixel) & 0xff;
        return palette[offset + PackedPixel(memory, address, column, bitsPerPixel)];
    }

    // Pixels are packed from the high bits of each byte on, the low byte of a word first.
    private static int PackedPixel(ushort[] memory, uint address, int column, int bitsPerPixel)
    {
        int value = 0;
        for (int bit = column * bitsPerPixel; bit < (column + 1) * bitsPerPixel; bit++)
        {
            ushort word = memory[address + bit / 16];
            int position = (bit & 8) + 7 - (bit & 7);
            value = (value << 1) | ((word >> position) & 1);
        }
        return value;
    }

    // An RGB555 colour over black, bit 15 being transparent.
    private static uint ExpectedColor(int color, bool blend, int level)
    {
        if ((color & 0x8000) != 0)
        {
            return 0xff000000;
        }
        uint result = 0xff;
        for (int shift = 10; shift >= 0; shift -= 5)
        {
            int channel = (color >> shift) & 31;
            if (blend)
            {
                channel = channel * level / 32;
            }
            result = (result << 8) | (uint)((channel << 3) | (channel >> 2));
        }
        return result;
    }
}
