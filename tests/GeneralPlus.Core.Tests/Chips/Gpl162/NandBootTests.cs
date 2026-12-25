// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Cpu;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

public sealed class NandBootTests
{
    private static byte[] Image(int pages = 2, uint destination = 0x300)
    {
        var image = new byte[528 * pages];
        "PGandnandn"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(10), 0x4321);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), destination);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(24), (ushort)pages);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(64), 0xf165); // nop
        return image;
    }

    [Fact]
    public void HeaderSelectsLoadAddressAndPageCountAndSkipsSpareBytes()
    {
        byte[] image = Image(35);
        image[512] = 0xab;
        image[528] = 0xcd;
        image[^17] = 0x56;
        var chip = new Gpl162xx(image);
        Assert.Equal(0x4321, chip.Read(0x7820));
        Assert.Equal(0xcd, chip.Read(0x400));
        Assert.Equal(0x5600, chip.Read(0x25ff));
        Assert.Equal(0x320u, chip.Cpu.ProgramCounter);
        chip.StepInstruction();
        Assert.Equal(0x321u, chip.Cpu.ProgramCounter);
    }

    [Fact]
    public void RejectsMalformedOrOutOfRangeBootBlocks()
    {
        Assert.Throws<InvalidDataException>(() => new Gpl162xx(new byte[528]));
        Assert.Throws<InvalidDataException>(() => new Gpl162xx(Image()[..^1]));
        Assert.Throws<InvalidDataException>(() => new Gpl162xx(Image()[..528]));
        Assert.Throws<InvalidDataException>(() => new Gpl162xx(Image(destination: 0x2f00)));
        Assert.Throws<InvalidDataException>(() => new Gpl162xx(Image(destination: uint.MaxValue)));
    }

    [Fact]
    public void NandLatchesRowAndColumnOnHighAddressAndPacksFifoBytes()
    {
        byte[] image = Image();
        Array.Resize(ref image, 257 * 528);
        int page = 256 * 528;
        image[page + 257] = 0x78;
        image[page + 258] = 0x56;
        image[page + 259] = 0x34;
        image[page + 260] = 0x12;
        image[page + 513] = 0xa5;
        var chip = new Gpl162xx(image);
        chip.Write(0x7851, 0x90);
        chip.Write(0x7853, 0);
        Assert.Equal(0xc2, chip.Read(0x7854));
        Assert.Equal(0x76, chip.Read(0x7854));
        chip.Write(0x7851, 0x50);
        chip.Write(0x7852, 1);
        chip.Write(0x7853, 1);
        Assert.Equal(0xa5, chip.Read(0x7854));
        chip.Write(0x7851, 1);
        chip.Write(0x7853, 1);
        chip.Write(0x7a81, 0x7854);
        chip.Write(0x7a82, 0x0100);
        chip.Write(0x7a85, 0x12);
        chip.Write(0x7a83, 4);
        chip.Write(0x7a86, 0x7000);
        chip.Write(0x7a80, 0x1089);
        Assert.Equal(0x5678, chip.Read(0x120100));
        Assert.Equal(0x1234, chip.Read(0x120101));
        Assert.Equal(1, chip.Read(0x7abf));
        chip.Write(0x7abf, 1);
        Assert.Equal(0, chip.Read(0x7abf));
        Assert.Equal(7, chip.NandReads);
    }

    [Fact]
    public void FrameSchedulerMatchesSingleSteppingWithNonIntegralTimerPeriod()
    {
        var stepped = new Gpl162xx(Image());
        var batched = new Gpl162xx(Image());
        foreach (var chip in new[] { stepped, batched })
        {
            chip.Write(0x320, 0xee41);
            chip.Write(0x78ca, 0xffcd);
            chip.Write(0x78c8, 0x6062);
            chip.Write(0x7062, 1);
        }
        batched.RunFrame();
        for (ulong i = 0; i < batched.Instructions; i++)
        {
            stepped.StepInstruction();
        }
        Assert.Equal(stepped.Cycles, batched.Cycles);
        Assert.Equal(stepped.Cpu.ProgramCounter, batched.Cpu.ProgramCounter);
        Assert.Equal(stepped.VerticalBlanks, batched.VerticalBlanks);
        Assert.Equal(stepped.Cpu.State.PendingInterrupts, batched.Cpu.State.PendingInterrupts);
        Assert.Equal(stepped.Read(0x78a1), batched.Read(0x78a1));
    }

    [Fact]
    public void TimerBAndVideoInterruptsAreLatchedUntilAcknowledged()
    {
        var chip = new Gpl162xx(Image());
        chip.Write(0x320, 0xee41); // jump to self
        chip.Write(0x78ca, 0xffff);
        chip.Write(0x78c8, 0x6062);
        chip.Write(0x7062, 1);
        for (int i = 0; i < 800000 && chip.Frames == 0; i++)
        {
            chip.StepInstruction();
        }
        const uint irq4 = 1u << (UnspCpu.Irq0Line + 4);
        const uint irq5 = irq4 << 1;
        Assert.Equal(irq4 | irq5, chip.Cpu.State.PendingInterrupts);
        Assert.Equal(0x2000, chip.Read(0x78a1));
        chip.Write(0x78c8, 0xe062);
        Assert.Equal(irq5, chip.Cpu.State.PendingInterrupts);
        Assert.Equal(0x0801, chip.Read(0x7063));
        chip.Write(0x7063, 1);
        Assert.Equal(0u, chip.Cpu.State.PendingInterrupts);
    }

    [Fact]
    public void SpriteTransferUsesSelectedBankAndInclusiveCount()
    {
        var chip = new Gpl162xx(Image());
        chip.Write(0x20, 1);
        chip.Write(0x21, 2);
        chip.Write(0x707e, 1);
        chip.Write(0x7070, 0x20);
        chip.Write(0x7071, 0x7401);
        chip.Write(0x7072, 1);
        Assert.Equal(0, chip.Read(0x7072));
        Assert.Equal(1, chip.Read(0x7401));
        Assert.Equal(2, chip.Read(0x7402));
        chip.Write(0x707e, 0);
        Assert.Equal(0, chip.Read(0x7401));
    }

    [Fact]
    public void SpriteTransferInterruptsOnlyWhenEnabled()
    {
        var chip = new Gpl162xx(Image());
        chip.Write(0x7072, 1);
        Assert.Equal(0, chip.Read(0x7063));
        chip.Write(0x7062, 4);
        chip.Write(0x7072, 1);
        Assert.Equal(4, chip.Read(0x7063));
        Assert.Equal(1u << (UnspCpu.Irq0Line + 5), chip.Cpu.State.PendingInterrupts);
        chip.Write(0x7063, 4);
        Assert.Equal(0u, chip.Cpu.State.PendingInterrupts);
    }

    [Theory]
    [InlineData(0x7860, 0)]
    [InlineData(0x7868, 1)]
    [InlineData(0x7870, 2)]
    public void OutputPinsFollowTheLatchThatDataAndBufferWritesShare(uint data, int port)
    {
        var chip = new Gpl162xx(Image());
        chip.Buttons[port] = 0x00f0;
        chip.Write(data + 2, 0xff00);
        chip.Write(data + 1, 0xa50f);
        Assert.Equal(0xa5f0, chip.Read(data));
        Assert.Equal(0xa50f, chip.Read(data + 1));
        chip.Write(data, 0x3c00);
        Assert.Equal(0x3c00, chip.Read(data + 1));
        Assert.Equal(0x3cf0, chip.Read(data));
    }

    [Fact]
    public void DmaStartsOnceBothItsLengthAndEnableAreWritten()
    {
        var chip = new Gpl162xx(Image());
        chip.Write(0x100, 0x1234);
        chip.Write(0x7a80, 1);
        chip.Write(0x7a81, 0x100);
        chip.Write(0x7a82, 0x200);
        Assert.Equal(0, chip.Read(0x7abf));
        chip.Write(0x7a83, 1);
        Assert.Equal(0x1234, chip.Read(0x200));
        Assert.Equal(1, chip.Read(0x7abf));
        Assert.Equal(0, chip.Read(0x7a83));
        // Without a new length, enabling again moves nothing.
        chip.Write(0x7abf, 1);
        chip.Write(0x7a80, 1);
        Assert.Equal(0, chip.Read(0x7abf));
    }

    [Theory]
    [InlineData(0x78c0, 0x1000, 4, 0x6064)]
    [InlineData(0x78d0, 0x4000, 4, 0x6063)]
    [InlineData(0x78d8, 0x8000, 4, 0x6061)]
    [InlineData(0x78b0, 0x0100, 7, 0x6003)]
    [InlineData(0x78b2, 0x0400, 6, 0x6003)]
    public void TimersAndTimebasesRaiseTheirInterruptLine(uint control, int status, int line, int value)
    {
        var chip = new Gpl162xx(Image());
        chip.Write(0x320, 0xee41);
        if (control >= 0x78c0)
        {
            chip.Write(control + 2, 0xffff);
        }
        chip.Write(control, (ushort)value);
        for (int frame = 0; frame < 9 && chip.Read(0x78a1) == 0; frame++)
        {
            chip.RunFrame();
        }
        Assert.Equal(status, chip.Read(0x78a1));
        Assert.Equal(1u << (UnspCpu.Irq0Line + line), chip.Cpu.State.PendingInterrupts);
        chip.Write(control, (ushort)(value | 0x8000));
        Assert.Equal(0u, chip.Cpu.State.PendingInterrupts);
        Assert.Empty(chip.UnmodelledFeatures);
    }

    [Theory]
    [InlineData(0x70e0)]
    [InlineData(0x70e1)]
    public void RandomWordsChangeOnEachReadAndRepeatAfterReset(uint register)
    {
        var chip = new Gpl162xx(Image());
        ushort[] Words() => Enumerable.Range(0, 8).Select(_ => chip.Read(register)).ToArray();
        ushort[] words = Words();
        Assert.All(words, word => Assert.True(word < 0x8000));
        Assert.True(words.Distinct().Count() > 1);
        chip.Reset();
        Assert.Equal(words, Words());
    }

    [Fact]
    public void FeaturesTheModelLacksAreReportedOnceAndClearedByReset()
    {
        var chip = new Gpl162xx(Image());
        chip.Write(0x78e0, 0x2067);
        chip.Write(0x78e0, 0x2067);
        chip.Write(0x780d, 0x5005);
        Assert.Equal(["timer E clock source 7", "CPU HALT"], chip.UnmodelledFeatures);
        chip.Reset();
        Assert.Empty(chip.UnmodelledFeatures);
    }

    [Theory]
    [InlineData(0x7012, 0x70b4)]
    [InlineData(0x700c, 0x70ba)]
    public void TilePagesFetchMapsFromExternalRam(uint attributes, uint high)
    {
        var chip = new Gpl162xx(Image());
        chip.Write(0x707f, 0x42);
        chip.Write(attributes + 1, 10);
        chip.Write(attributes + 2, 0x1234);
        chip.Write(high, 3);
        chip.Write(0x31234, 1);
        chip.Write(8, 0xffff);
        chip.Write(0x7303, 0x7c00);
        var pixels = new uint[320];
        chip.Render(pixels, 320, 1);
        Assert.Equal(0xffff0000u, pixels[0]);
        Assert.Equal(0xff000000u, pixels[8]);
    }
}
