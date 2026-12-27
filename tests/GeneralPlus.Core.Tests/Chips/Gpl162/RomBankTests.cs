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
        return chip.Read(WindowStart + physical % WindowStart);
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
}
