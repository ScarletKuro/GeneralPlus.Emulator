// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests.Storage;

public sealed class ParallelRomEncodingTests
{
    private const ushort Key = 0x3b90;

    // The output bits from the highest, as the decoder takes them from the scrambled word.
    private static readonly int[] BitOrder = [3, 1, 11, 9, 6, 14, 0, 2, 8, 7, 13, 15, 4, 5, 12, 10];

    private static byte[] Rom()
    {
        var image = new byte[0x20000];
        for (int word = 0; word < image.Length / 2; word++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * word), (ushort)(word * 31));
        }
        for (int vector = 0xfff6; vector < 0x10000; vector++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * vector), 0x9000);
        }
        return image;
    }

    private static byte[] Scramble(byte[] image)
    {
        var scrambled = new byte[image.Length];
        for (int offset = 0; offset < image.Length; offset += 2)
        {
            int word = BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(offset));
            int source = 0;
            for (int bit = 0; bit < 16; bit++)
            {
                source |= ((word >> (15 - bit)) & 1) << BitOrder[bit];
            }
            BinaryPrimitives.WriteUInt16LittleEndian(scrambled.AsSpan(offset), (ushort)(source ^ Key));
        }
        return scrambled;
    }

    [Fact]
    public void AScrambledRomIsDecodedAndAPlainOneIsNot()
    {
        byte[] plain = Rom();
        Assert.Same(plain, ParallelRomEncoding.Normalize(plain));
        Assert.Equal(plain, ParallelRomEncoding.Normalize(Scramble(plain)));
    }

    [Fact]
    public void BothOrdersCanStart()
    {
        Assert.True(Gpl162xx.CanStartFrom(Rom()));
        Assert.True(Gpl162xx.CanStartFrom(Scramble(Rom())));
    }

    [Fact]
    public void DataWithoutVectorsInEitherOrderIsLeftAlone()
    {
        var data = new byte[0x20000];
        Assert.False(Gpl162xx.CanStartFrom(data));
        Assert.Same(data, ParallelRomEncoding.Normalize(data));
    }

    /// <summary>An encoded word can look blank: 0xcf15 is stored as 0xffff.</summary>
    [Fact]
    public void AScrambledResetVectorMayLookBlank()
    {
        byte[] plain = Rom();
        BinaryPrimitives.WriteUInt16LittleEndian(plain.AsSpan(2 * 0xfff7), 0xcf15);
        byte[] scrambled = Scramble(plain);
        Assert.Equal(0xffff, BinaryPrimitives.ReadUInt16LittleEndian(scrambled.AsSpan(2 * 0xfff7)));

        Assert.True(Gpl162xx.CanStartFrom(scrambled));
        Assert.Equal(plain, ParallelRomEncoding.Normalize(scrambled));
    }

    /// <summary>Data for another chip often ends in padding where a ROM has its vectors.</summary>
    [Fact]
    public void DataWithBlankVectorsIsNoRom()
    {
        byte[] data = Rom();
        data.AsSpan(2 * 0xfff6, 20).Fill(0xff);

        Assert.False(Gpl162xx.CanStartFrom(data));
        Assert.Same(data, ParallelRomEncoding.Normalize(data));
    }

    /// <summary>Decoding turns a blank file into one repeated word, which can look like an address.</summary>
    [Theory]
    [InlineData(0xff)]
    [InlineData(0x00)]
    public void ABlankFileIsNoRom(byte fill)
    {
        var blank = new byte[0x100000];
        Array.Fill(blank, fill);

        Assert.False(Gpl162xx.CanStartFrom(blank));
        Assert.Same(blank, ParallelRomEncoding.Normalize(blank));
    }
}
