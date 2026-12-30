// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Video;
using Xunit;

namespace GeneralPlus.Core.Tests.Peripherals.Video;

public sealed partial class VideoRenderingTests
{
    private const uint Graphics = 0x10000;

    [Theory]
    [InlineData(0x01, 0x0000, 0)]
    [InlineData(0x01, 0x4000, 0)]
    [InlineData(0x01, 0x8000, 2)]
    [InlineData(0x11, 0x0000, 0)]
    [InlineData(0x11, 0x4000, 1)]
    [InlineData(0x11, 0x8000, 2)]
    [InlineData(0x11, 0xc000, 3)]
    public void SegmentRegistersSelectTheTextPalette(int paletteControl, int segment, int expected)
    {
        foreach (int layerControl in (int[])[0x0a, 0x09])
        {
            ushort[] memory = PaletteMemory(paletteControl);
            memory[0x702b] = (ushort)(1 | segment);
            memory[0x7012] = layerControl == 0x09 ? (ushort)0x33 : (ushort)3;
            memory[0x7013] = (ushort)layerControl;
            memory[0x7014] = 0x100;
            memory[0x100] = 1;

            Assert.Equal(PaletteColor(expected), RenderPalettes(memory, new ushort[4096]));
        }
    }

    [Theory]
    [InlineData(0x00, 0x0000, 0x00, 0)]
    [InlineData(0x01, 0x0000, 0x00, 1)]
    [InlineData(0x01, 0x8000, 0x80, 3)]
    [InlineData(0x11, 0x0000, 0x00, 0)]
    [InlineData(0x11, 0x0000, 0x80, 1)]
    [InlineData(0x11, 0x8000, 0x00, 2)]
    [InlineData(0x11, 0x8000, 0x80, 3)]
    public void SpriteAttributesSelectTheSpritePalette(int paletteControl, int attribute, int extended, int expected)
    {
        ushort[] memory = PaletteMemory(paletteControl);
        memory[0x702d] = 1;
        memory[0x7042] = 3;
        var sprites = new ushort[4096];
        sprites[0] = 1;
        sprites[3] = (ushort)(3 | attribute);
        sprites[0x400] = (ushort)extended;

        Assert.Equal(PaletteColor(expected), RenderPalettes(memory, sprites));
    }

    [Theory]
    [InlineData(0x00ff, 0x0000, 0xff0000ffu)]
    [InlineData(0xff00, 0x0000, 0xff00ff00u)]
    [InlineData(0x0000, 0x00ff, 0xffff0000u)]
    [InlineData(0xffff, 0x01ff, 0xff000000u)]
    public void WidePaletteCombinesTheTwoBanks(int low, int high, uint expected)
    {
        ushort[] memory = PaletteMemory(3);
        memory[0x702b] = 1;
        memory[0x7012] = 0x33;
        memory[0x7013] = 0x0b;
        var colors = new ushort[4096];
        colors[5] = (ushort)low;
        colors[512 + 5] = (ushort)high;
        var pixels = new uint[320 * 240];

        new VideoRenderer(memory).Render(memory, colors, new ushort[4096], pixels, 320, 240, extendedPages: true);

        Assert.Equal(expected, pixels[0]);
        Assert.Equal(low, colors[5]);
    }

    private static uint PaletteColor(int palette) => 0xff000000 | ((uint)(palette + 1) * 0x21);

    private static ushort[] PaletteMemory(int paletteControl)
    {
        var memory = new ushort[0x20000];
        Array.Fill(memory, (ushort)0x0505, (int)Graphics, 0xa000);
        memory[0x703a] = (ushort)paletteControl;
        memory[0x707f] = 0x40;
        return memory;
    }

    private static uint RenderPalettes(ushort[] memory, ushort[] sprites)
    {
        var colors = new ushort[4096];
        for (int palette = 0; palette < 4; palette++)
        {
            // Blue levels 4, 8, 12 and 16 expand to multiples of 0x21.
            colors[(palette * 256) + 5] = (ushort)((palette + 1) * 4);
        }
        var pixels = new uint[320 * 240];
        new VideoRenderer(memory).Render(memory, colors, sprites, pixels, 320, 240, extendedPages: true);
        return pixels[0];
    }
}
