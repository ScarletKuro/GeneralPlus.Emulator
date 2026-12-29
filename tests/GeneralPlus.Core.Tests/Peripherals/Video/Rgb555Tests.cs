// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Video;
using Xunit;

namespace GeneralPlus.Core.Tests.Peripherals.Video;

public sealed class Rgb555Tests
{
    // Every colour in whole vectors, and pixels left over behind them.
    private const int Length = 0x8000 + 5;

    [Fact]
    public void EveryColorConvertsAsThroughEightBits()
    {
        var words = new ushort[Length];
        var expected = new ushort[Length];
        for (int i = 0; i < Length; i++)
        {
            words[i] = (ushort)((i * 7) & 0x7fff);
            expected[i] = (ushort)(((Channel(words[i] >> 10) / 8) << 11) | ((Channel(words[i] >> 5) / 4) << 5) | (Channel(words[i]) / 8));
        }
        var converted = new ushort[Length + 1];
        Rgb555.ToRgb565(words, converted);
        Assert.Equal(expected, converted[..Length]);
        Assert.Equal(0, converted[Length]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(100)]
    [InlineData(255)]
    public void ARendererFadesBothFormatsAlike(int fade)
    {
        var video = new VideoRenderer(GraphicsMemory.Create(_ => 0x5555));
        var memory = new ushort[0x9000];
        var palette = new ushort[4096];
        var sprites = new ushort[4096];
        memory[0x7030] = (ushort)fade;
        memory[0x7042] = 3;
        sprites[0] = 1;
        var pixels = new uint[128 * 128];
        var words = new ushort[128 * 128];
        for (int color = 0; color < 0x8000; color += 0x333)
        {
            palette[1] = (ushort)color;
            video.Render(memory, palette, sprites, pixels);
            video.RenderRgb565(memory, palette, sprites, words, 128, 128, extendedPages: false, default, firstLine: 0, lineStep: 1);
            Assert.Equal(pixels.Select(pixel => (ushort)(((pixel >> 8) & 0xf800) | ((pixel >> 5) & 0x07e0) | ((pixel >> 3) & 0x001f))), words);
        }
    }

    private static int Channel(int bits)
    {
        int five = bits & 31;
        return (five * 8) + (five / 4);
    }
}
