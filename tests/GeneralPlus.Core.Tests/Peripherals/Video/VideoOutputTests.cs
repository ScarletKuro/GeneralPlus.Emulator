// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices;
using GeneralPlus.Core.Peripherals.Video;
using Xunit;

namespace GeneralPlus.Core.Tests.Peripherals.Video;

public sealed class VideoOutputTests
{
    /// <summary>Every length up to two vectors and the pixels left over behind them.</summary>
    [Fact]
    public void RgbaBytesFollowInMemoryOrder()
    {
        for (int length = 0; length <= 11; length++)
        {
            var pixels = new uint[length];
            var expected = new byte[4 * (length + 1)];
            for (int i = 0; i < length; i++)
            {
                byte red = (byte)((16 * i) + 1);
                byte green = (byte)((16 * i) + 2);
                byte blue = (byte)((16 * i) + 3);
                byte alpha = (byte)(255 - i);
                pixels[i] = (uint)((alpha << 24) | (red << 16) | (green << 8) | blue);
                new[] { red, green, blue, alpha }.CopyTo(expected, 4 * i);
            }
            var converted = new uint[length + 1];
            VideoOutput.ToRgba(pixels, converted);
            Assert.Equal(expected, MemoryMarshal.AsBytes<uint>(converted).ToArray());
        }
    }
}
