// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

public sealed class RomBankTests
{
    private const int BankSize = 8 * 1024 * 1024;
    private const uint PortBBuffer = 0x7869;
    private const uint PortBDirection = 0x786a;
    private const uint PortBAttribute = 0x786b;
    private const uint PortDBuffer = 0x7879;
    private const uint PortDDirection = 0x787a;
    private const uint PortDAttribute = 0x787b;
    private const uint Routine = 0x9100;
    private const uint External = 0x30000;
    private const int ExternalStart = 0x20000;
    // A word above the first 8 MiB of a part.
    private const int LargeOffset = 0x600123;

    /// <summary>
    /// Four parts whose code at the same address loads their own number, plus one, into R1.
    /// </summary>
    private static Gpl162xx Chip()
    {
        var image = new byte[4 * BankSize];
        for (int bank = 0; bank < 4; bank++)
        {
            Span<byte> part = image.AsSpan(bank * BankSize, BankSize);
            Put(part, 0xfff7, 0x9000);
            Put(part, 0x9000, 0xee41); // jump to self
            Put(part, (int)Routine, (ushort)(0x9241 + bank)); // r1 = bank + 1
            Put(part, (int)Routine + 1, 0xee41);
            Put(part, (int)External - ExternalStart, (ushort)(0x1000 + bank));
        }
        var chip = new Gpl162xx(image, CartridgeFormat.Rom);
        chip.ConnectRomBanks(new PortPin(3, 15), new PortPin(1, 5));
        return chip;
    }

    private static void Put(Span<byte> part, int word, ushort value)
        => BinaryPrimitives.WriteUInt16LittleEndian(part[(2 * word)..], value);

    private static void Select(Gpl162xx chip, int bank)
    {
        chip.Write(PortDAttribute, 0x8000);
        chip.Write(PortBAttribute, 0x0020);
        chip.Write(PortDDirection, 0x8000);
        chip.Write(PortBDirection, 0x0020);
        chip.Write(PortDBuffer, (ushort)((bank & 1) << 15));
        chip.Write(PortBBuffer, (ushort)((bank >> 1) << 5));
    }

    [Fact]
    public void ThePinsSelectWhatTheWholeBusShows()
    {
        Gpl162xx chip = Chip();
        Assert.Equal(4, chip.RomBankCount);
        for (int bank = 3; bank >= 0; bank--)
        {
            Select(chip, bank);

            Assert.Equal(bank, chip.RomBank);
            Assert.Equal(0x1000 + bank, chip.Read(External));
            Assert.Equal(0x9241 + bank, chip.Read(Routine));
        }
    }

    [Fact]
    public void LinesTheChipDoesNotDriveAreLowWhateverTheInputsPull()
    {
        Gpl162xx chip = Chip();
        chip.Write(PortDBuffer, 0x8000);
        chip.Write(PortDAttribute, 0); // Pulled high.
        Assert.Equal(0, chip.RomBank);
        chip.Write(PortDAttribute, 0x8000); // Floating.
        Assert.Equal(0, chip.RomBank);
        chip.Write(PortDDirection, 0x8000);
        Assert.Equal(1, chip.RomBank);
        chip.Write(PortDDirection, 0);
        Assert.Equal(0, chip.RomBank);
    }

    [Fact]
    public void CodeDecodedFromAnotherPartIsNotReused()
    {
        Gpl162xx chip = Chip();
        foreach (int bank in new[] { 0, 1, 2, 1, 0 })
        {
            Select(chip, bank);
            chip.Cpu.SetProgramCounter(Routine);
            chip.RunFrame();
            Assert.Equal((uint)bank + 1, chip.Cpu.State.Registers[1]);
        }
    }

    [Fact]
    public void ResetShowsTheFirstPart()
    {
        Gpl162xx chip = Chip();
        Select(chip, 3);
        chip.Reset();
        Assert.Equal(0, chip.RomBank);
        Assert.Equal(0x1000, chip.Read(External));
        Assert.Equal(Chip().CreateCheckpoint(), chip.CreateCheckpoint());
    }

    [Fact]
    public void ACheckpointRestoresThePartOverARunningMachine()
    {
        Gpl162xx saved = Chip();
        Select(saved, 2);
        saved.RunFrame();
        byte[] checkpoint = saved.CreateCheckpoint();
        Gpl162xx running = Chip();
        Select(running, 1);
        running.RunFrame();

        byte[] damaged = checkpoint[..^1];
        Assert.False(running.TryRestoreCheckpoint(damaged, out _));
        Assert.Equal(0x1001, running.Read(External));

        Assert.True(running.TryRestoreCheckpoint(checkpoint, out string? error), error);
        Assert.Equal(2, running.RomBank);
        Assert.Equal(0x1002, running.Read(External));
        Assert.Equal(checkpoint, running.CreateCheckpoint());
    }

    /// <summary>Four parts of 16 MiB, which two pins select, with a marker near the end of each.</summary>
    private static Gpl162xx LargeParts()
    {
        var image = new byte[8 * BankSize];
        for (int bank = 0; bank < 4; bank++)
        {
            Span<byte> part = image.AsSpan(bank * 2 * BankSize, 2 * BankSize);
            Put(part, 0xfff7, 0x9000);
            Put(part, 0x9000, 0xee41); // jump to self
            Put(part, (int)External - ExternalStart, (ushort)(0x1000 + bank));
            Put(part, LargeOffset, (ushort)(0x2000 + bank));
        }
        var chip = new Gpl162xx(image, CartridgeFormat.Rom);
        chip.ConnectRomBanks(new PortPin(3, 15), new PortPin(1, 5));
        return chip;
    }

    /// <summary>Reads the marker, which lies above 8 MiB, through the bank window.</summary>
    private static ushort ReadLargeMarker(Gpl162xx chip)
    {
        const uint WindowStart = 0x200000;
        uint physical = ExternalStart + LargeOffset;
        chip.Write(0x7810, (ushort)(physical / WindowStart));
        return chip.Read(WindowStart + (physical % WindowStart));
    }

    [Fact]
    public void FewerPinsMeanLargerParts()
    {
        Gpl162xx chip = LargeParts();
        Assert.Equal(4, chip.RomBankCount);
        for (int bank = 3; bank >= 0; bank--)
        {
            Select(chip, bank);

            Assert.Equal(bank, chip.RomBank);
            Assert.Equal(0x1000 + bank, chip.Read(External));
            Assert.Equal(0x2000 + bank, ReadLargeMarker(chip));
        }
    }

    [Fact]
    public void LargePartsSurviveResetAndRestore()
    {
        Gpl162xx saved = LargeParts();
        Select(saved, 2);
        saved.RunFrame();
        byte[] checkpoint = saved.CreateCheckpoint();
        Gpl162xx running = LargeParts();
        Select(running, 1);
        running.RunFrame();

        Assert.True(running.TryRestoreCheckpoint(checkpoint, out string? error), error);
        Assert.Equal(0x2002, ReadLargeMarker(running));

        running.Reset();
        Assert.Equal(0x2000, ReadLargeMarker(running));
    }

    [Fact]
    public void ARomTheBusReachesHasNoBankPins()
    {
        var chip = new Gpl162xx(new byte[BankSize], CartridgeFormat.Rom);
        Assert.Equal(1, chip.RomBankCount);
        Assert.Throws<InvalidOperationException>(() => chip.ConnectRomBanks(new PortPin(3, 15)));
    }

    /// <summary>Instructions read the same words as the bus, up to the end of a 16 MiB part and beyond it.</summary>
    [Theory]
    [InlineData(1, 0x3f0000, 0x4321)]
    [InlineData(3, 0x3f0000, 0x5678)]
    [InlineData(4, 0x21fffe, 0x7654)]
    [InlineData(4, 0x230000, 0)]
    [InlineData(0, 0x230000, 0x1357)]
    [InlineData(0, 0x203000, 0)]
    public void InstructionsReadTheWholePartThroughTheWindow(ushort bank, int address, int expected)
    {
        var image = new byte[4 * BankSize];
        Put(image, 0xfff7, 0x9000);
        Put(image, 0x9000, 0xee41); // jump to self
        Put(image, 0x3f0000 - ExternalStart, 0x4321);
        Put(image, 0x7f0000 - ExternalStart, 0x5678);
        Put(image, 0x81fffe - ExternalStart, 0x7654);
        Put(image, 0x30000 - ExternalStart, 0x1357);
        var chip = new Gpl162xx(image, CartridgeFormat.Rom);
        chip.ConnectRomBanks(new PortPin(3, 15));
        chip.Write(0x3000, 0x2468); // Internal RAM is not part of bank 0.
        chip.Write(0x7810, bank);
        ushort[] program = [0x9309, (ushort)address, 0x96e1, 0xd713, 0x0102, 0xee41]; // r1 = address; r3 = ds:[r1]; [0x102] = r3; jump to self
        for (uint word = 0; word < program.Length; word++)
        {
            chip.Write(0x200 + word, program[word]);
        }
        chip.Cpu.DataSegment = (ushort)(address >> 16);
        chip.Cpu.SetProgramCounter(0x200);

        chip.RunFrame();

        Assert.Equal(expected, chip.Read(0x0102));
        Assert.Equal(expected, chip.Read((uint)address));
    }
}
