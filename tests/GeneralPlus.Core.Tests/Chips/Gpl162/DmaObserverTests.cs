// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Peripherals.Dma;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

/// <summary>The accesses diagnostics see DMA make, and that seeing them changes nothing.</summary>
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

    [Theory]
    [InlineData(0x1081, 512, 256)]
    [InlineData(0x1085, 7, 4)]
    [InlineData(0x9081, 7, 4)]
    [InlineData(0x9085, 7, 7)]
    [InlineData(0x9885, 8, 8)]
    public void EveryWordOfANandBlockIsSeenAndTheMachineEndsTheSame(ushort mode, ushort length, int expectedWords)
    {
        Gpl162xx plain = NandTransferTests.Chip(byteByByte: false);
        Gpl162xx observed = NandTransferTests.Chip(byteByByte: false);
        var words = new List<DmaAccess>();
        observed.DmaAccessed = words.Add;
        foreach (Gpl162xx chip in new[] { plain, observed })
        {
            chip.Write(0x7851, 0);
            chip.Write(0x7852, 0x0100);
            chip.Write(0x7853, 0);
            Transfer(chip, 0x7854, 0x30000, length, mode);
        }

        // Two bytes from the port make a word.
        Assert.Equal(3 * expectedWords, words.Count);
        Assert.Equal(2L * expectedWords, plain.NandReads);
        Assert.Equal(observed.NandPosition, plain.NandPosition);
        for (int index = 0; index < expectedWords; index++)
        {
            DmaAccess[] word = words.GetRange(3 * index, 3).ToArray();
            Assert.Equal((0x7854u, false, 0x7854u, false), (word[0].Address, word[0].Write, word[1].Address, word[1].Write));
            Assert.Equal(new DmaAccess(0, 0x30000 + (uint)index, observed.Memory[0x30000 + index], true, 0x7854), word[2]);
            Assert.Equal(word[2].Value, (ushort)(word[0].Value | (word[1].Value << 8)));
        }
        Assert.Equal(plain.CreateCheckpoint(), observed.CreateCheckpoint());
    }

    /// <summary>Copies within sprite RAM take one step unless seen: apart, onto themselves, backwards and forwards, and past its end.</summary>
    [Theory]
    [InlineData(0x7400, 0x7500, 0x100)]
    [InlineData(0x7400, 0x7401, 0x3ff)]
    [InlineData(0x7410, 0x7417, 100)]
    [InlineData(0x7417, 0x7410, 100)]
    [InlineData(0x7420, 0x7420, 8)]
    [InlineData(0x7400, 0x7500, 0)]
    [InlineData(0x7500, 0x77f0, 0x20)]
    [InlineData(0x77f0, 0x7400, 0x20)]
    public void CopiesWithinSpriteMemoryEndTheSame(uint source, uint destination, ushort length)
    {
        foreach (ushort mode in (ReadOnlySpan<ushort>)[0x4009, 0x4029, 0x4049, 0x4089, 0x5009])
        {
            Gpl162xx plain = NandTransferTests.Chip(byteByByte: false);
            Gpl162xx observed = NandTransferTests.Chip(byteByByte: false);
            observed.DmaAccessed = _ => { };
            foreach (Gpl162xx chip in new[] { plain, observed })
            {
                chip.Write(0x707e, 1);
                for (uint index = 0; index < 0x400; index++)
                {
                    chip.Write(0x7400 + index, (ushort)(index * 7));
                }
                Transfer(chip, source, destination, length, mode);
            }
            Assert.Equal(observed.Sprites, plain.Sprites);
            Assert.Equal(observed.CreateCheckpoint(), plain.CreateCheckpoint());
        }
    }

    [Fact]
    public void SpriteCopiesAreSeen()
    {
        Gpl162xx chip = NandTransferTests.Chip(byteByByte: false);
        chip.Write(0x300, 0x1234);
        chip.Write(0x301, 0x5678);
        var words = new List<DmaAccess>();
        chip.DmaAccessed = words.Add;

        chip.Write(0x7070, 0x300);
        chip.Write(0x7071, 0x10);
        chip.Write(0x7072, 1);

        Assert.Equal(
        [
            new DmaAccess(DmaAccess.SpriteCopy, 0x300, 0x1234, false, 0x7410),
            new DmaAccess(DmaAccess.SpriteCopy, 0x7410, 0x1234, true, 0x300),
            new DmaAccess(DmaAccess.SpriteCopy, 0x301, 0x5678, false, 0x7411),
            new DmaAccess(DmaAccess.SpriteCopy, 0x7411, 0x5678, true, 0x301)
        ], words);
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

    [Theory]
    [InlineData(0, 0x30000u, 0x230000u)]
    [InlineData(0, 0x230000u, 0x30000u)]
    [InlineData(0, 0x0300u, null)] // the window shows only external memory
    [InlineData(1, 0x30000u, null)]
    [InlineData(2, 0x230000u, null)]
    public void OnlyBankZeroRepeatsTheDirectPart(int bank, uint address, uint? expected)
    {
        Gpl162xx chip = NandTransferTests.Chip(byteByByte: false);
        chip.Write(0x7810, (ushort)bank);

        Assert.Equal(expected, chip.CpuAlias(address));
        if (expected is uint alias)
        {
            chip.Write(address, 0xbeef);
            Assert.Equal(0xbeef, chip.Peek(alias));
        }
    }
}
