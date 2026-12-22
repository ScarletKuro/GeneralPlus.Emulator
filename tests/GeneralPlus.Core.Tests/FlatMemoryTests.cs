// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Sound;
using GeneralPlus.Core.Peripherals.Video;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class FlatMemoryTests
{
    [Fact]
    public void PeripheralsRefuseAnArrayWhoseLengthCannotWrapAddresses()
    {
        Assert.Throws<ArgumentException>(() => new VideoRenderer(new ushort[0x9000]));
        Assert.Throws<ArgumentException>(() => new SpgSoundProcessor(new ushort[0x9000]));
        Assert.Throws<ArgumentException>(() => new VideoRenderer(Array.Empty<ushort>()));
    }

    [Fact]
    public void RendererDrawsTheSameFrameFromAnArrayAsThroughACallback()
    {
        var random = new Random(1);
        var memory = new ushort[0x10000];
        for (int i = 0; i < memory.Length; i++)
        {
            memory[i] = (ushort)random.Next(0x10000);
        }
        Array.Clear(memory, 0x7000, 0x800);
        // One 16-bit-mapped page and the graphics base, both reaching past the end so that addresses wrap.
        memory[0x7010] = 5;
        memory[0x7012] = 3;
        memory[0x7013] = 8;
        memory[0x7014] = 0xff00;
        memory[0x7020] = 0x3fe;
        memory[0x707f] = 1;
        var palette = new ushort[4096];
        for (int i = 0; i < palette.Length; i++)
        {
            palette[i] = (ushort)random.Next(0x8000);
        }
        var direct = new uint[128 * 128];
        var called = new uint[128 * 128];

        new VideoRenderer(memory).Render(memory, palette, new ushort[4096], direct);
        new VideoRenderer(address => memory[address & 0xffff]).Render(memory, palette, new ushort[4096], called);

        Assert.Equal(called, direct);
        Assert.True(direct.Distinct().Count() > 2);
    }
}
