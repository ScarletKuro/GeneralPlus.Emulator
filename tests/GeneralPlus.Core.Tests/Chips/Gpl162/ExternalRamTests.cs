// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

/// <summary>RAM on the chip select after the ROM's, reached through the banked window.</summary>
public sealed class ExternalRamTests
{
    private const int RomSize = 8 * 1024 * 1024;
    private const int RamSize = Gpl162xx.MaximumExternalRamSize;
    private const uint BankSwitch = 0x7810;
    // Bank 2 shows physical 0x400000 on at 0x200000; the ROM ends and the RAM starts at 0x420000.
    private const uint LastRomWord = 0x21ffff;
    private const uint FirstRamWord = 0x220000;

    private static byte[] Rom()
    {
        var image = new byte[RomSize];
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * 0xfff7), 0x9000);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * 0x9000), 0xee41); // jump to self
        return image;
    }

    private static Gpl162xx Chip(int ramSize = RamSize)
    {
        var chip = new Gpl162xx(Rom(), CartridgeFormat.Rom, ramSize);
        chip.Write(BankSwitch, 2);
        return chip;
    }

    [Fact]
    public void OnlyTheRamBehindTheRomTakesWrites()
    {
        Gpl162xx chip = Chip();
        chip.Write(LastRomWord, 0x1234);
        chip.Write(FirstRamWord, 0x5678);
        Assert.Equal(0, chip.Read(LastRomWord));
        Assert.Equal(0x5678, chip.Read(FirstRamWord));
        Assert.Equal(0x5678, chip.Peek(FirstRamWord));

        Gpl162xx without = Chip(ramSize: 0);
        without.Write(FirstRamWord, 0x5678);
        Assert.Equal(0, without.Read(FirstRamWord));
    }

    /// <summary>The RAM ends in bank 4; the banks behind it share one block cache.</summary>
    [Fact]
    public void BanksBehindTheRamNeedNoCacheOfTheirOwn()
    {
        Gpl162xx chip = Chip();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (ushort bank = 5; bank < 64; bank++)
        {
            chip.Write(BankSwitch, bank);
        }
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 3 * 1024 * 1024 / 2);
    }

    [Fact]
    public void CodeRunsFromTheRamAndCanBeReplaced()
    {
        Gpl162xx chip = Chip();
        // r1 = value; [0x100] = r1; jump to self
        Load(1);
        chip.Cpu.SetProgramCounter(FirstRamWord);
        chip.RunFrame();
        Assert.Equal(1, chip.Read(0x100));

        Load(2);
        chip.Cpu.SetProgramCounter(FirstRamWord);
        chip.RunFrame();
        Assert.Equal(2, chip.Read(0x100));

        void Load(ushort value)
        {
            uint address = FirstRamWord;
            foreach (ushort word in new ushort[] { 0x9309, value, 0xd311, 0x0100, 0xee41 })
            {
                chip.Write(address++, word);
            }
        }
    }

    [Fact]
    public void ResizingTheRomWindowMovesTheSameRamAndRestoresTheHiddenRom()
    {
        const uint chipSelect = 0x7820;
        const uint relocated = 0x30000;
        byte[] image = Rom();
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * 0x10000), 0x1234);
        var chip = new Gpl162xx(image, CartridgeFormat.Rom, RamSize);
        chip.Write(BankSwitch, 2);
        chip.Write(FirstRamWord, 0xabcd);

        chip.Write(chipSelect, 0x000f);
        Assert.Equal(0xabcd, chip.Read(relocated));
        Assert.Equal(0, chip.Peek(FirstRamWord + 0x10000));
        chip.Write(relocated - 1, 1);
        Assert.Equal(0, chip.Read(relocated - 1));
        chip.Write(relocated, 0x5678);
        byte[] checkpoint = chip.CreateCheckpoint();

        chip.Write(chipSelect, 0x3f0f);
        Assert.Equal(0x1234, chip.Read(relocated));
        Assert.Equal(0x5678, chip.Read(FirstRamWord));
        chip.Write(FirstRamWord, 0);
        Assert.True(chip.TryRestoreCheckpoint(checkpoint, out string? error), error);
        Assert.Equal(0x5678, chip.Peek(relocated));

        chip.Reset();
        chip.Write(relocated, 1);
        Assert.Equal(0x1234, chip.Read(relocated));
        chip.Write(BankSwitch, 2);
        Assert.Equal(0, chip.Read(FirstRamWord));
    }

    [Fact]
    public void ACheckpointHoldsTheRamAndAResetClearsIt()
    {
        Gpl162xx chip = Chip();
        chip.Write(FirstRamWord, 0x1111);
        chip.Write(BankSwitch, 4);
        // The last word of the RAM, physical 0x81ffff.
        chip.Write(0x21ffff, 0x2222);
        byte[] checkpoint = chip.CreateCheckpoint();

        Gpl162xx restored = Chip();
        restored.Write(FirstRamWord + 1, 0x3333);
        Assert.True(restored.TryRestoreCheckpoint(checkpoint, out string? error), error);
        Assert.Equal(checkpoint, restored.CreateCheckpoint());
        Assert.Equal(0x2222, restored.Read(0x21ffff));
        restored.Write(BankSwitch, 2);
        Assert.Equal(0x1111, restored.Read(FirstRamWord));
        Assert.Equal(0, restored.Read(FirstRamWord + 1));

        restored.Reset();
        restored.Write(BankSwitch, 2);
        Assert.Equal(0, restored.Read(FirstRamWord));
    }

    /// <summary>The state hashes the RAM in pages of 64 KiB, the last of which may be shorter.</summary>
    [Theory]
    [InlineData(0x8000)]
    [InlineData(0x10000)]
    [InlineData(0x18000)]
    public void TheDiagnosticStateCoversRamOfAnySize(int size)
    {
        Gpl162xx chip = Chip(size);
        byte[] before = chip.CreateDiagnosticState();

        chip.Write(FirstRamWord + ((uint)size / 2) - 1, 1);

        Assert.NotEqual(before, chip.CreateDiagnosticState());
    }

    [Fact]
    public void OnlyABoardWithOneRomBankCanAddRam()
    {
        Assert.Throws<ArgumentException>(() => new Gpl162xx(new byte[2 * RomSize], CartridgeFormat.Rom, RamSize));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Gpl162xx(Rom(), CartridgeFormat.Rom, RamSize + 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Gpl162xx(Rom(), CartridgeFormat.Rom, -2));
    }
}
