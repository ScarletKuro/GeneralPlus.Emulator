// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Video;
using Xunit;

namespace GeneralPlus.Core.Tests.Peripherals.Video;

public sealed class Rgb565Tests
{
    // Whole vectors, and pixels left over behind them.
    private const int Length = 0x10000 + 5;

    [Fact]
    public void EveryColorExpands()
    {
        var words = new ushort[Length];
        for (int i = 0; i < Length; i++)
        {
            words[i] = (ushort)(i * 7);
        }
        var colors = new uint[Length + 1];

        Rgb565.Expand(words, colors);

        for (int i = 0; i < Length; i++)
        {
            int red = words[i] >> 11;
            int green = (words[i] >> 5) & 63;
            int blue = words[i] & 31;
            uint expected = 0xff000000 | (uint)((((red << 3) | (red >> 2)) << 16) | (((green << 2) | (green >> 4)) << 8) | (blue << 3) | (blue >> 2));
            Assert.True(colors[i] == expected, $"Pixel {i}: {colors[i]:x8}, expected {expected:x8}.");
        }
        Assert.Equal(0u, colors[Length]);
    }
}
