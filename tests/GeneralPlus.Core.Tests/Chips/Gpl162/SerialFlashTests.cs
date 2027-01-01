// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips;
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
        Assert.Equal(new CartridgeHeader(ChipFamily.Gpl162xx, CartridgeFormat.Spi), CartridgeFile.DetectHeader(image));
        var chip = new Gpl162xx(image, CartridgeFormat.Spi);
        Assert.Equal(0x30020u, chip.Cpu.ProgramCounter);
        Assert.Equal(0x44, chip.Read(0x7820));
        Assert.Equal(0xab00, chip.Read(0x301ff));
        Assert.Equal(0, chip.Read(0x30200));
        chip.Write(0x301ff, 1);
        Assert.Equal(1, chip.Peek(0x301ff));
        chip.Reset();
        Assert.Equal(0xab00, chip.Read(0x301ff));
        image[24] = 0;
        Assert.Throws<InvalidDataException>(() => new Gpl162xx(image, CartridgeFormat.Spi));
    }

    private static void Command(Gpl162xx chip, params byte[] bytes)
    {
        chip.Write(0x7869, 16);
        chip.Write(0x786b, 16);
        chip.Write(0x786a, 16);
        chip.Write(0x7869, 0);
        foreach (byte value in bytes)
        {
            chip.Write(0x7942, value);
            chip.Read(0x7944);
        }
    }

    [Fact]
    public void RestoreResumesAReadFromProgrammedFlash()
    {
        var chip = new Gpl162xx(Image(), CartridgeFormat.Spi);
        Command(chip, 6);
        Command(chip, 0x12, 0, 0, 4, 0, 0x55);
        Command(chip, 0x13, 0, 0, 3, 255);
        chip.Write(0x7942, 0);
        byte[] checkpoint = chip.CreateCheckpoint();
        chip.Read(0x7944);
        Command(chip, 5);
        Assert.True(chip.TryRestoreCheckpoint(checkpoint, out string? error), error);
        Assert.Equal(1, chip.Read(0x7943));
        Assert.Equal(0xab, chip.Read(0x7944));
        chip.Write(0x7942, 0);
        Assert.Equal(0x55, chip.Read(0x7944));
        Command(chip, 6);
        Command(chip, 0x12, 0, 0, 4, 0, 0);
        Assert.False(chip.TryRestoreCheckpoint(checkpoint, out _));
    }

    [Fact]
    public void TheFlashAnswersOnlyWhileItsPinIsDrivenLow()
    {
        var chip = new Gpl162xx(Image(), CartridgeFormat.Spi);
        // The latch is low from reset, but the pin is still an input.
        Assert.Equal(0xff, Identify(chip));
        chip.Write(0x786b, 16);
        chip.Write(0x786a, 16);
        Assert.Equal(0xc2, Identify(chip));
        chip.Write(0x7869, 16);
        Assert.Equal(0xff, Identify(chip));
        // A clear attribute bit inverts the output.
        chip.Write(0x786b, 0);
        Assert.Equal(0xc2, Identify(chip));
    }

    private static ushort Identify(Gpl162xx chip)
    {
        chip.Write(0x7942, 0x9f);
        chip.Read(0x7944);
        chip.Write(0x7942, 0);
        return chip.Read(0x7944);
    }

    [Fact]
    public void AFailedRestartLeavesTheMachineAsItWas()
    {
        var chip = new Gpl162xx(Image(), CartridgeFormat.Spi);
        chip.Write(0x30100, 0x1234);
        Command(chip, 6);
        Command(chip, 0x21, 0, 0, 0, 0);
        chip.RunFrame();
        byte[] before = chip.CreateCheckpoint();
        Assert.Throws<InvalidDataException>(chip.Reset);
        Assert.Equal(before, chip.CreateCheckpoint());
        Assert.Equal(0x1234, chip.Peek(0x30100));
    }

    [Fact]
    public void OnlySectorsThatDifferFromTheImageAreCaptured()
    {
        byte[] image = Image();
        image.AsSpan(0x3000, 0x1000).Fill(0xff);
        var chip = new Gpl162xx(image, CartridgeFormat.Spi);
        Assert.Empty(chip.CaptureFlashChanges());
        Command(chip, 6);
        Command(chip, 0x21, 0, 0, 0x30, 0);
        Assert.Empty(chip.CaptureFlashChanges());
        Command(chip, 6);
        Command(chip, 0x12, 0, 0, 0x30, 5, 0x5a);
        byte[] changes = chip.CaptureFlashChanges();
        Assert.Equal(4 + 4096, changes.Length);
        Assert.Equal([3, 0, 0, 0, 0xff, 0xff, 0xff, 0xff, 0xff, 0x5a], changes[..10]);
        chip.Reset();
        Assert.Equal(changes, chip.CaptureFlashChanges());
    }

    [Fact]
    public void PairedDmaClocksOneBytePerReceiveAcrossTheFifoBoundary()
    {
        var chip = new Gpl162xx(Image(), CartridgeFormat.Spi);
        Command(chip, 0x13, 0, 0, 3, 0xf0);
        ReceiveWithDma(chip);
        Assert.Equal(0xab00, chip.Read(0x107));
        Assert.Equal(0, chip.Read(0x7943));
    }

    [Fact]
    public void DmaReceivesTheBytesAlreadyInTheFifoFirst()
    {
        byte[] image = Image();
        for (int i = 0; i < 17; i++)
        {
            image[0x200 + i] = (byte)(0x10 + i);
        }
        var chip = new Gpl162xx(image, CartridgeFormat.Spi);
        Command(chip, 0x13, 0, 0, 2, 0);
        chip.Write(0x7942, 0);
        ReceiveWithDma(chip);
        Assert.Equal(0x1110, chip.Read(0x100));
        Assert.Equal(0x1f1e, chip.Read(0x107));
        Assert.Equal(1, chip.Read(0x7943));
        Assert.Equal(0x20, chip.Read(0x7944));
    }

    [Fact]
    public void DmaSendsTheAddressOfARead()
    {
        var chip = new Gpl162xx(Image(), CartridgeFormat.Spi);
        Command(chip, 0x13);
        SendWithDma(chip, 0, 0, 3, 0xff);
        // The flash returned a byte for each one of the address.
        Assert.Equal(4, chip.Read(0x7943));
        chip.Write(0x7940, 0x800);
        Assert.Equal(0, chip.Read(0x7943));
        chip.Write(0x7942, 0);
        Assert.Equal(0xab, chip.Read(0x7944));
    }

    [Theory]
    [InlineData(0x13, 5)]
    [InlineData(0x0c, 6)]
    public void PairedDmaCarriesAWholeRead(byte command, int header)
    {
        byte[] image = Image();
        for (int i = 0; i < 32; i++)
        {
            image[0x200 + i] = (byte)(0x10 + i);
        }
        var chip = new Gpl162xx(image, CartridgeFormat.Spi);
        Command(chip);
        byte[] sent = new byte[32];
        sent[0] = command;
        sent[3] = 2;
        SendWithDma(chip, sent);
        byte[] checkpoint = chip.CreateCheckpoint();
        byte[] expected = [.. new byte[header], .. image.AsSpan(0x200, 32 - header)];
        Assert.Equal(expected, Receive(chip));
        Assert.Equal(0, chip.Read(0x7943));
        // Bytes the sending channel is ahead by are part of the machine's state.
        Assert.True(chip.TryRestoreCheckpoint(checkpoint, out string? error), error);
        Assert.Equal(expected, Receive(chip));
        // The read goes on after exactly the bytes that were clocked.
        chip.Write(0x7942, 0);
        Assert.Equal(image[0x200 + 32 - header], chip.Read(0x7944));

        static byte[] Receive(Gpl162xx chip)
        {
            chip.Write(0x7a91, 0x7944);
            chip.Write(0x7a92, 0x100);
            chip.Write(0x7a93, 32);
            chip.Write(0x7a90, 0x588d);
            return [.. Enumerable.Range(0, 32).Select(i => (byte)(chip.Read((uint)(0x100 + (i / 2))) >> (i % 2 * 8)))];
        }
    }

    [Fact]
    public void DmaErasesAndProgramsWithoutReadingTheAnswers()
    {
        var chip = new Gpl162xx(Image(), CartridgeFormat.Spi);
        Command(chip, 6);
        Command(chip);
        SendWithDma(chip, 0x21, 0, 0, 0x30, 0);
        Command(chip, 6);
        Command(chip);
        SendWithDma(chip, [0x12, 0, 0, 0x30, 0, .. Enumerable.Range(1, 20).Select(i => (byte)i)]);
        byte[] changes = chip.CaptureFlashChanges();
        Assert.Equal([3, 0, 0, 0, .. Enumerable.Range(1, 20).Select(i => (byte)i), 0xff], changes[..25]);
    }

    /// <summary>Sends bytes packed two to a word, as many as the length says.</summary>
    private static void SendWithDma(Gpl162xx chip, params byte[] bytes)
    {
        for (int i = 0; i < bytes.Length; i += 2)
        {
            int high = i + 1 < bytes.Length ? bytes[i + 1] : 0xee;
            chip.Write((uint)(0x200 + (i / 2)), (ushort)(bytes[i] | (high << 8)));
        }
        chip.Write(0x7a88, 0x200);
        chip.Write(0x7a89, 0x200);
        chip.Write(0x7a8a, 0x7942);
        chip.Write(0x7a8b, (ushort)bytes.Length);
        chip.Write(0x7a88, 0xe44d);
    }

    private static void ReceiveWithDma(Gpl162xx chip)
    {
        chip.Write(0x7a89, 0x004f);
        chip.Write(0x7a8a, 0x7942);
        chip.Write(0x7a8b, 16);
        chip.Write(0x7a88, 0xe4cd);
        chip.Write(0x7a91, 0x7944);
        chip.Write(0x7a92, 0x100);
        chip.Write(0x7a93, 16);
        chip.Write(0x7a90, 0x588d);
    }
}
