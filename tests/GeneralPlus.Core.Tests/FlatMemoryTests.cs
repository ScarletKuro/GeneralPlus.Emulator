// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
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

    /// <summary>The two ways machines give a renderer their memory: a bus with RAM and flash, and one array.</summary>
    [Theory]
    [InlineData(0x2000)]
    [InlineData(0xa000)]
    public void RendererDrawsTheSameFrameFromAnArrayAsThroughABus(int graphics)
    {
        const int TileMap = 0x1000;
        var random = new Random(1);
        var flash = new byte[0x100000];
        random.NextBytes(flash);
        var bus = new MemoryBus(flashImage: flash);
        for (int i = 0; i < 0x7000; i++)
        {
            bus.Memory[i] = (ushort)random.Next(0x10000);
        }
        for (int i = 0; i < 64 * 32; i++)
        {
            bus.Memory[TileMap + i] = (ushort)random.Next(64);
        }
        // The bus has no peripherals to read registers from.
        ushort[] memory = GraphicsMemory.Create(address => address is >= 0x7000 and < 0x8000 ? (ushort)0 : bus.ReadDevice(address));

        uint[] fromBus = Draw(new VideoRenderer(bus), TileMap, graphics);

        Assert.Equal(fromBus, Draw(new VideoRenderer(memory), TileMap, graphics));
        Assert.True(fromBus.Distinct().Count() > 2);
    }

    [Fact]
    public void AddressesPastTheEndOfAnArrayWrap()
    {
        var random = new Random(1);
        ushort[] memory = GraphicsMemory.Create(_ => (ushort)random.Next(0x10000));
        // The map and the graphics both reach past the end.
        const int TileMap = 0xff00;
        const int Graphics = 0xff80;

        uint[] wrapped = Draw(new VideoRenderer(memory), TileMap, Graphics);

        Assert.Equal(Draw(new VideoRenderer([.. memory, .. memory]), TileMap, Graphics), wrapped);
        Assert.True(wrapped.Distinct().Count() > 2);
    }

    // One page of 8x8 tiles at 8 bits per pixel, in random colours.
    private static uint[] Draw(VideoRenderer video, int tileMap, int graphics)
    {
        var random = new Random(2);
        var registers = new ushort[0x9000];
        registers[0x7012] = 3;
        registers[0x7013] = 8;
        registers[0x7014] = (ushort)tileMap;
        registers[0x7020] = (ushort)(graphics / 64);
        registers[0x707f] = 1;
        var palette = new ushort[4096];
        for (int i = 0; i < palette.Length; i++)
        {
            palette[i] = (ushort)random.Next(0x8000);
        }
        var pixels = new uint[128 * 128];
        video.Render(registers, palette, new ushort[4096], pixels);
        return pixels;
    }
}
