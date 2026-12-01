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
}
