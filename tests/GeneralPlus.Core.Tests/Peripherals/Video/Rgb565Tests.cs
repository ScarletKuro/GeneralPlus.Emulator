// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Video;
using Xunit;

namespace GeneralPlus.Core.Tests.Peripherals.Video;

public sealed class Rgb565Tests
{
    // Whole vectors, and pixels left over behind them.
    private const int Length = 0x10000 + 5;

    [Fact]
    public void EveryColorExpandsAndPacksBack()
    {
        var words = new ushort[Length];
        for (int i = 0; i < Length; i++)
        {
            words[i] = (ushort)(i * 7);
        }
        var colors = new uint[Length + 1];
        var packed = new ushort[Length + 1];

        Rgb565.Expand(words, colors);
        Rgb565.Pack(colors.AsSpan(0, Length), packed);

        for (int i = 0; i < Length; i++)
        {
            int red = words[i] >> 11;
            int green = words[i] >> 5 & 63;
            int blue = words[i] & 31;
            uint expected = 0xff000000 | (uint)((red << 3 | red >> 2) << 16 | (green << 2 | green >> 4) << 8 | blue << 3 | blue >> 2);
            Assert.True(colors[i] == expected, $"Pixel {i}: {colors[i]:x8}, expected {expected:x8}.");
        }
        Assert.Equal(words, packed[..Length]);
        Assert.Equal((0u, (ushort)0), (colors[Length], packed[Length]));
    }

    [Fact]
    public void PackingDropsTheLowerBits()
    {
        var random = new Random(1);
        var colors = new uint[Length];
        for (int i = 0; i < Length; i++)
        {
            colors[i] = (uint)random.NextInt64(1L << 32);
        }
        var packed = new ushort[Length];

        Rgb565.Pack(colors, packed);

        for (int i = 0; i < Length; i++)
        {
            uint expected = (colors[i] >> 19 & 31) << 11 | (colors[i] >> 10 & 63) << 5 | (colors[i] >> 3 & 31);
            Assert.True(packed[i] == expected, $"Pixel {i}: {packed[i]:x4}, expected {expected:x4}.");
        }
    }
}
