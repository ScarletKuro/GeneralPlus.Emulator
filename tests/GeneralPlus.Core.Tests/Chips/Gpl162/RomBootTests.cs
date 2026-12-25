// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

public sealed class RomBootTests
{
    private const uint BankSwitch = 0x7810;
    private const int ExternalStart = 0x20000;
    private const ushort JumpToSelf = 0xee41;

    /// <summary>A ROM whose reset vector leads to an endless loop at 0x9000.</summary>
    private static byte[] Rom(int size = 8 * 1024 * 1024)
    {
        var image = new byte[size];
        Put(image, 0xfff7, 0x9000);
        Put(image, 0x9000, JumpToSelf);
        return image;
    }

    private static void Put(byte[] image, int word, params ushort[] values)
    {
        foreach (ushort value in values)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * word++), value);
        }
    }

    private static Gpl162xx Start(byte[] image) => new(image, CartridgeFormat.Rom);

    [Fact]
    public void TheResetVectorComesFromTheRom()
    {
        byte[] image = Rom();
        Put(image, 0x8000, 0x1234);
        Gpl162xx chip = Start(image);

        Assert.Equal(0x9000u, chip.Cpu.ProgramCounter);
        Assert.Equal(0x1234, chip.Read(0x8000));
        Assert.Equal(0x1234, chip.Read(ExternalStart + 0x8000));
        chip.RunFrame();
        Assert.Equal(0x9000u, chip.Cpu.ProgramCounter);
    }

    [Fact]
    public void WritesDoNotChangeTheRom()
    {
        byte[] image = Rom();
        Put(image, 0xa000, 0x1111);
        Gpl162xx chip = Start(image);

        chip.Write(0xa000, 0x2222);
        chip.Write(ExternalStart + 0xa000, 0x2222);
        // By DMA too.
        chip.Write(0x100, 0x2222);
        CopyByDma(chip, 0x100, ExternalStart + 0xa000);

        Assert.Equal(0x1111, chip.Read(0xa000));
        Assert.Equal(0x1111, chip.Read(ExternalStart + 0xa000));
    }

    [Fact]
    public void TheBankWindowReachesTheWholeRom()
    {
        byte[] image = Rom();
        Put(image, 0x200000 - ExternalStart, 0x1001);
        Put(image, 0x400000 - ExternalStart, 0x2002);
        Put(image, 0x41ffff - ExternalStart, 0x2fff);
        Put(image, 0x30000 - ExternalStart, 0x0003);
        Gpl162xx chip = Start(image);

        Assert.Equal(1, chip.Read(BankSwitch));
        Assert.Equal(0x1001, chip.Read(0x200000));
        chip.Write(BankSwitch, 2);
        Assert.Equal(0x2002, chip.Read(0x200000));
        Assert.Equal(0x2002, chip.Peek(0x200000));
        Assert.Equal(0x2fff, chip.Read(0x21ffff));
        // Beyond the ROM.
        Assert.Equal(0, chip.Read(0x240000));
        chip.Write(BankSwitch, 0);
        Assert.Equal(0x0003, chip.Read(0x230000));
        // The memory in front of the window does not move.
        Assert.Equal(0x0003, chip.Read(0x30000));
    }

    [Fact]
    public void DmaReadsPhysicalAddressesWhateverTheBank()
    {
        byte[] image = Rom();
        Put(image, 0x200010 - ExternalStart, 0x5555);
        Put(image, 0x400010 - ExternalStart, 0x6666);
        Gpl162xx chip = Start(image);
        chip.Write(BankSwitch, 2);

        CopyByDma(chip, 0x200010, 0x100);
        CopyByDma(chip, 0x400010, 0x101);

        Assert.Equal(0x5555, chip.Read(0x100));
        Assert.Equal(0x6666, chip.Read(0x101));
    }

    [Fact]
    public void CodeInTheBankWindowFollowsTheBank()
    {
        byte[] image = Rom();
        // r1 = 1 in one bank and r1 = 2 in the other, then a jump to itself.
        Put(image, 0x200000 - ExternalStart, 0x9241, JumpToSelf);
        Put(image, 0x400000 - ExternalStart, 0x9242, JumpToSelf);
        Gpl162xx chip = Start(image);

        Assert.Equal(1u, RunWindow(1));
        Assert.Equal(2u, RunWindow(2));
        Assert.Equal(1u, RunWindow(1));

        uint RunWindow(ushort bank)
        {
            chip.Write(BankSwitch, bank);
            chip.Cpu.SetProgramCounter(0x200000);
            chip.RunFrame();
            return chip.Cpu.State.Registers[1];
        }
    }

    [Fact]
    public void ACheckpointResumesWithoutHoldingTheRom()
    {
        byte[] image = Rom();
        new Random(1).NextBytes(image.AsSpan(2 * 0x20000));
        Gpl162xx chip = Start(image);
        chip.Write(BankSwitch, 2);
        chip.Write(0x100, 0xbeef);
        chip.RunFrame();
        byte[] checkpoint = chip.CreateCheckpoint();
        Assert.True(checkpoint.Length < 300_000, $"{checkpoint.Length} bytes");

        Gpl162xx resumed = Start(image);
        Assert.True(resumed.TryRestoreCheckpoint(checkpoint, out string? error), error);
        Assert.Equal(0xbeef, resumed.Read(0x100));
        Assert.Equal(chip.Read(0x200123), resumed.Read(0x200123));
        chip.RunFrame();
        resumed.RunFrame();
        Assert.Equal(chip.CreateDiagnosticState(), resumed.CreateDiagnosticState());
    }

    [Theory]
    [InlineData(64 * 1024)]
    [InlineData(12 * 1024 * 1024)]
    [InlineData(136 * 1024 * 1024)]
    public void ImagesThatCannotHoldTheVectorsOrDoNotFitAreRejected(int size)
    {
        Assert.Throws<InvalidDataException>(() => Start(new byte[size]));
    }

    /// <summary>Copies one word with DMA channel 0.</summary>
    private static void CopyByDma(Gpl162xx chip, uint source, uint destination)
    {
        chip.Write(0x7a81, (ushort)source);
        chip.Write(0x7a84, (ushort)(source >> 16));
        chip.Write(0x7a82, (ushort)destination);
        chip.Write(0x7a85, (ushort)(destination >> 16));
        chip.Write(0x7a83, 1);
        chip.Write(0x7a80, 0x0089);
    }
}
