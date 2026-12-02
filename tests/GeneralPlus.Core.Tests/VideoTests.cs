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
                video.DrawSprites(false, 1, 0, false, clip, y, layer, 0, palette, sprites);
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
}
