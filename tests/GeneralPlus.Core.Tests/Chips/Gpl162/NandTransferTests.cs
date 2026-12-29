// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

/// <summary>NAND blocks copied in one step against the same transfer read byte by byte.</summary>
public sealed class NandTransferTests
{
    private const uint Destination = 0x30000;

    internal static Gpl162xx Chip(bool byteByByte)
    {
        var image = new byte[4 * 528];
        "PGandnandn"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x300);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(24), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(64), 0xee41); // jump to self
        for (int i = 528; i < image.Length; i++)
        {
            image[i] = (byte)((i * 7) + (i / 256));
        }
        var chip = new Gpl162xx(image);
        if (byteByByte)
        {
            // Something that watches the registers sees every read.
            chip.RegisterAccessed = static (_, _, _) => { };
        }
        return chip;
    }

    private static void Transfer(Gpl162xx chip, uint destination, uint length)
    {
        chip.Write(0x7a81, 0x7854);
        chip.Write(0x7a84, 0);
        chip.Write(0x7a82, (ushort)destination);
        chip.Write(0x7a85, (ushort)(destination >> 16));
        chip.Write(0x7a86, (ushort)(length >> 16));
        chip.Write(0x7a83, (ushort)length);
        chip.Write(0x7a80, 0x1081);
    }

    [Theory]
    [InlineData(0x00, 0x0100u, 512u)] // a page
    [InlineData(0x00, 0x0100u, 528u)] // with its spare area
    [InlineData(0x00, 0x0100u, 600u)] // past the end of the page
    [InlineData(0x01, 0x0203u, 101u)] // an odd count in the second half
    [InlineData(0x50, 0x0204u, 40u)] // the spare area and past it
    [InlineData(0x00, 0x0900u, 64u)] // a page the chip does not have
    [InlineData(0x90, 0x0000u, 8u)] // the IDs
    [InlineData(0x70, 0x0000u, 8u)] // the status
    [InlineData(0xff, 0x0000u, 8u)] // no read command
    public void ABlockIsCopiedAsItsBytesAreRead(int command, uint address, uint length)
    {
        Gpl162xx whole = Chip(byteByByte: false);
        Gpl162xx bytes = Chip(byteByByte: true);
        foreach (Gpl162xx chip in new[] { whole, bytes })
        {
            chip.Write(0x7851, (ushort)command);
            chip.Write(0x7852, (ushort)address);
            chip.Write(0x7853, (ushort)(address >> 16));
            chip.Read(0x7854);
            Transfer(chip, Destination, length);
        }

        Assert.Equal(((length + 1) / 2 * 2) + 1, whole.NandReads);
        Assert.Equal(bytes.CreateCheckpoint(), whole.CreateCheckpoint());
        Assert.Equal(bytes.Read(0x7854), whole.Read(0x7854));
    }

    [Theory]
    [InlineData(0x1fff0u)] // starts below external memory
    [InlineData(0x43fff0u)] // ends above it
    public void ABlockPartlyOutsideExternalMemoryIsCopiedAsItsBytesAreRead(uint destination)
    {
        Gpl162xx whole = Chip(byteByByte: false);
        Gpl162xx bytes = Chip(byteByByte: true);
        foreach (Gpl162xx chip in new[] { whole, bytes })
        {
            chip.Write(0x7851, 0);
            chip.Write(0x7852, 0x0100);
            chip.Write(0x7853, 0);
            Transfer(chip, destination, 128);
        }

        Assert.Equal(bytes.CreateCheckpoint(), whole.CreateCheckpoint());
    }

    [Fact]
    public void CodeReplacedByABlockIsNotRunAgain()
    {
        Gpl162xx whole = Chip(byteByByte: false);
        Gpl162xx bytes = Chip(byteByByte: true);
        foreach (Gpl162xx chip in new[] { whole, bytes })
        {
            for (uint i = 0; i < 32; i++)
            {
                chip.Write(Destination + i, 0x0241); // r1 += 1
            }
            chip.Write(Destination + 32, 0xee61); // back to the start
            chip.Cpu.SetProgramCounter(Destination);
            chip.RunFrame();
            chip.Write(0x7851, 0);
            chip.Write(0x7852, 0x0100);
            chip.Write(0x7853, 0);
            Transfer(chip, Destination, 32);
            chip.RunFrame();
        }

        Assert.Equal(bytes.CreateCheckpoint(), whole.CreateCheckpoint());
    }
}
