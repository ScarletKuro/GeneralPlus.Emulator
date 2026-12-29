// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

public sealed class SerialFlashTests
{
    private static byte[] Image()
    {
        var image = new byte[1 << 20];
        "PGpssiipps"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x30000);
        image[24] = 2;
        image[10] = 0x44;
        image[1023] = 0xab;
        image[1024] = 0xff;
        return image;
    }

    [Fact]
    public void HeaderLoadsWholePagesIntoWritableRam()
    {
        byte[] image = Image();
        Assert.Equal(CartridgeFormat.SerialFlash, CartridgeFile.DetectFormat(image));
        var chip = new Gpl162xx(image, CartridgeFormat.SerialFlash);
        Assert.Equal(0x30020u, chip.Cpu.ProgramCounter);
        Assert.Equal(0x44, chip.Read(0x7820));
        Assert.Equal(0xab00, chip.Read(0x301ff));
        Assert.Equal(0, chip.Read(0x30200));
        chip.Write(0x301ff, 1);
        Assert.Equal(1, chip.Peek(0x301ff));
        chip.Reset();
        Assert.Equal(0xab00, chip.Read(0x301ff));
        image[24] = 0;
        Assert.Throws<InvalidDataException>(() => new Gpl162xx(image, CartridgeFormat.SerialFlash));
    }

    private static void Command(Gpl162xx chip, params byte[] bytes)
    {
        chip.Write(0x7869, 16);
        chip.Write(0x7869, 0);
        foreach (byte value in bytes)
        {
            chip.Write(0x7942, value);
            chip.Read(0x7944);
        }
    }

    [Fact]
    public void RestoreResumesAReadAndRollsBackProgrammedSectors()
    {
        var chip = new Gpl162xx(Image(), CartridgeFormat.SerialFlash);
        Command(chip, 6);
        Command(chip, 0x12, 0, 0, 4, 0, 0x55);
        Command(chip, 0x13, 0, 0, 3, 255);
        chip.Write(0x7942, 0);
        byte[] checkpoint = chip.CreateCheckpoint();
        chip.Read(0x7944);
        Command(chip, 6);
        Command(chip, 0x12, 0, 0, 4, 0, 0);
        Assert.True(chip.TryRestoreCheckpoint(checkpoint, out string? error), error);
        Assert.Equal(1, chip.Read(0x7943));
        Assert.Equal(0xab, chip.Read(0x7944));
        chip.Write(0x7942, 0);
        Assert.Equal(0x55, chip.Read(0x7944));
    }

    [Fact]
    public void PairedDmaClocksOneBytePerReceiveAcrossTheFifoBoundary()
    {
        var chip = new Gpl162xx(Image(), CartridgeFormat.SerialFlash);
        Command(chip, 0x13, 0, 0, 3, 0xf0);
        chip.Write(0x7a89, 0x004f);
        chip.Write(0x7a8a, 0x7942);
        chip.Write(0x7a8b, 16);
        chip.Write(0x7a88, 0xe4cd);
        chip.Write(0x7a91, 0x7944);
        chip.Write(0x7a92, 0x100);
        chip.Write(0x7a93, 16);
        chip.Write(0x7a90, 0x588d);
        Assert.Equal(0xab00, chip.Read(0x107));
        Assert.Equal(0, chip.Read(0x7943));
    }
}
