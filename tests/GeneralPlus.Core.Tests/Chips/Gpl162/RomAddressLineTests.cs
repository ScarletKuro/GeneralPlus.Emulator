// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

public sealed class RomAddressLineTests
{
    private const uint ExternalStart = 0x20000;
    private const int PartWords = 0x10000;

    /// <summary>A ROM whose every 64K words hold their own number.</summary>
    private static byte[] Image(int parts)
    {
        var image = new byte[parts * PartWords * 2];
        for (int part = 0; part < parts; part++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan((part * PartWords * 2) + 2), (ushort)(part + 1));
        }
        return image;
    }

    [Fact]
    public void ExchangedLinesExchangeThePartsTheySelect()
    {
        byte[] image = Image(64);
        byte[] original = [.. image];
        var chip = new Gpl162xx(image, CartridgeFormat.Rom);
        chip.SwapRomAddressLines(20, 21);
        chip.Reset();

        // A20 and A21 select sixteen and thirty-two of these parts.
        foreach (int part in new[] { 0, 5, 16, 31, 32, 47, 48, 59 })
        {
            int stored = (part & 15) | ((part & 16) << 1) | ((part & 32) >> 1);
            Assert.Equal(stored + 1, chip.Read(ExternalStart + (uint)(part * PartWords) + 1));
        }
        Assert.Equal(original, image);
    }

    [Theory]
    [InlineData(64, 20, 20)]
    [InlineData(64, 15, 20)]
    [InlineData(64, 20, 22)]
    [InlineData(32, 20, 21)]
    public void OtherLinesAreRefused(int parts, int first, int second)
    {
        var chip = new Gpl162xx(Image(parts), CartridgeFormat.Rom);
        Assert.Throws<InvalidOperationException>(() => chip.SwapRomAddressLines(first, second));
    }
}
