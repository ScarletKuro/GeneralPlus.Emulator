// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Peripherals.Dma;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

/// <summary>The words diagnostics see DMA move, and that seeing them changes nothing.</summary>
public sealed class DmaObserverTests
{
    private static void Transfer(Gpl162xx chip, uint source, uint destination, ushort length, ushort mode)
    {
        chip.Write(0x7a81, (ushort)source);
        chip.Write(0x7a84, (ushort)(source >> 16));
        chip.Write(0x7a82, (ushort)destination);
        chip.Write(0x7a85, (ushort)(destination >> 16));
        chip.Write(0x7a86, 0);
        chip.Write(0x7a83, length);
        chip.Write(0x7a80, mode);
    }

    [Fact]
    public void EveryWordOfANandBlockIsSeenAndTheMachineEndsTheSame()
    {
        Gpl162xx plain = NandTransferTests.Chip(byteByByte: false);
        Gpl162xx observed = NandTransferTests.Chip(byteByByte: false);
        var words = new List<DmaWord>();
        observed.DmaMoved = words.Add;
        foreach (Gpl162xx chip in new[] { plain, observed })
        {
            chip.Write(0x7851, 0);
            chip.Write(0x7852, 0x0100);
            chip.Write(0x7853, 0);
            Transfer(chip, 0x7854, 0x30000, 512, 0x1081);
        }

        Assert.Equal(256, words.Count);
        Assert.All(words, (word, index) =>
            Assert.Equal(new DmaWord(0, 0x7854, 0x30000 + (uint)index, observed.Memory[0x30000 + index]), word));
        Assert.Equal(plain.CreateCheckpoint(), observed.CreateCheckpoint());
    }

    [Fact]
    public void SpriteCopiesAreSeen()
    {
        Gpl162xx chip = NandTransferTests.Chip(byteByByte: false);
        chip.Write(0x300, 0x1234);
        chip.Write(0x301, 0x5678);
        var words = new List<DmaWord>();
        chip.DmaMoved = words.Add;

        chip.Write(0x7070, 0x300);
        chip.Write(0x7071, 0x10);
        chip.Write(0x7072, 1);

        Assert.Equal([new DmaWord(DmaWord.SpriteCopy, 0x300, 0x7410, 0x1234), new DmaWord(DmaWord.SpriteCopy, 0x301, 0x7411, 0x5678)], words);
    }

    [Theory]
    [InlineData(1, 0x30000u, 0x30000u)]
    [InlineData(1, 0x210000u, 0x210000u)]
    [InlineData(1, 0x410000u, null)] // the window shows bank 1
    [InlineData(2, 0x410000u, 0x210000u)]
    [InlineData(2, 0x210000u, null)]
    [InlineData(2, 0x30000u, 0x30000u)] // the direct part is always there
    public void DmaAddressesTranslateToWhatTheCpuSees(int bank, uint address, uint? expected)
    {
        Gpl162xx chip = NandTransferTests.Chip(byteByByte: false);
        chip.Write(0x7810, (ushort)bank);

        Assert.Equal(expected, chip.CpuAddress(address));
        if (expected is uint visible)
        {
            chip.Write(0x300, 0xbeef);
            Transfer(chip, 0x300, address, 1, 0x0001);
            Assert.Equal(0xbeef, chip.Peek(visible));
        }
    }
}
