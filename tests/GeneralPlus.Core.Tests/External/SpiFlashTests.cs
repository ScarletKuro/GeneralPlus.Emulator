// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.External;
using Xunit;

namespace GeneralPlus.Core.Tests.External;

public sealed class SpiFlashTests
{
    [Fact]
    public void JedecIdentificationUsesTheConfiguredChip()
    {
        var flash = CreateErasedFlash();
        flash.ManufacturerId = 0xc8;
        flash.MemoryType = 0x40;

        flash.Begin(0x9f);

        Assert.Equal((byte)0xc8, flash.Transfer(0));
        Assert.Equal((byte)0x40, flash.Transfer(0));
        Assert.Equal((byte)0x14, flash.Transfer(0));
    }

    [Fact]
    public void QuadEnableWriteRequiresWriteEnableAndSurvivesReset()
    {
        var flash = CreateErasedFlash();
        flash.ManufacturerId = 0xc8;
        flash.Begin(0x31);
        flash.Transfer(2);
        flash.Begin(0x35);
        Assert.Equal((byte)0, flash.Transfer(0));

        flash.Begin(6);
        flash.Begin(0x31);
        flash.Transfer(2);
        flash.Reset();
        flash.Begin(0x35);

        Assert.Equal((byte)2, flash.Transfer(0));
        Assert.False(flash.CaptureState().WriteEnabled);
    }

    [Fact]
    public void GigaDeviceCombinedStatusWriteStoresStatusBeforeConfiguration()
    {
        var flash = CreateErasedFlash();
        flash.ManufacturerId = 0xc8;
        flash.Begin(6);
        flash.Begin(1);
        flash.Transfer(0x1c);
        flash.Transfer(2);

        flash.Begin(5);
        Assert.Equal((byte)0x1c, flash.Transfer(0));
        flash.Begin(0x35);
        Assert.Equal((byte)2, flash.Transfer(0));
        Assert.False(flash.CaptureState().WriteEnabled);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(0x100000, true)]
    [InlineData(0x180000, false)]
    [InlineData(0x800000, true)]
    [InlineData(0x2000000, true)]
    [InlineData(0x4000000, false)]
    public void SupportedCapacityRequiresPowerOfTwoWithinChipLimits(long size, bool expected)
    {
        Assert.Equal(expected, SpiFlash.IsSupportedCapacity(size));
    }

    [Fact]
    public void ProgrammingRequiresWriteEnable()
    {
        var flash = CreateErasedFlash();

        Program(flash, 0x123, 0x42);

        Assert.Equal((byte)255, flash.Data.Span[0x123]);
        Assert.False(flash.Dirty);
    }

    [Fact]
    public void ProgrammingWrapsInsideTheCurrentPage()
    {
        var flash = CreateErasedFlash();
        flash.Begin(6);

        Program(flash, 0xfe, 0xa5, 0x5a, 0x42);

        Assert.Equal((byte)0xa5, flash.Data.Span[0xfe]);
        Assert.Equal((byte)0x5a, flash.Data.Span[0xff]);
        Assert.Equal((byte)0x42, flash.Data.Span[0]);
        Assert.Equal((byte)255, flash.Data.Span[0x100]);
        Assert.True(flash.Dirty);
    }

    [Fact]
    public void ProgrammingCanOnlyClearBits()
    {
        var flash = CreateErasedFlash();
        flash.Begin(6);
        Program(flash, 0x123, 0xa5);
        // A completed program clears write enable; each program needs its own.
        flash.Begin(6);

        Program(flash, 0x123, 0x0f);

        Assert.Equal((byte)0x05, flash.Data.Span[0x123]);
    }

    [Fact]
    public void SectorErasePreservesAdjacentSectorAndClearsWriteEnable()
    {
        var flash = CreateErasedFlash();
        flash.Begin(6);
        Program(flash, 0x123, 0);
        flash.Begin(6);
        Program(flash, 0x1123, 0x42);
        flash.Begin(6);

        flash.Begin(0x20);
        Address(flash, 0x123);

        Assert.Equal((byte)255, flash.Data.Span[0x123]);
        Assert.Equal((byte)0x42, flash.Data.Span[0x1123]);
        Assert.False(flash.CaptureState().WriteEnabled);
    }

    [Fact]
    public void ProgrammingDoesNotModifyTheSourceImage()
    {
        var image = new byte[0x100000];
        Array.Fill(image, (byte)255);
        var flash = new SpiFlash(image);
        flash.Begin(6);

        Program(flash, 0x123, 0);

        Assert.Equal((byte)255, image[0x123]);
        Assert.Equal((byte)0, flash.Data.Span[0x123]);
    }

    [Fact]
    public void ResetPreservesFlashContentsButClearsWriteEnable()
    {
        var flash = CreateErasedFlash();
        flash.Begin(6);
        Program(flash, 0x123, 0x42);

        flash.Reset();

        Assert.Equal((byte)0x42, flash.Data.Span[0x123]);
        Assert.True(flash.Dirty);
        Assert.False(flash.CaptureState().WriteEnabled);
    }

    [Fact]
    public void UnsupportedImageSizeIsRejected()
    {
        Assert.ThrowsAny<ArgumentException>(() => new SpiFlash(new byte[1]));
    }

    [Fact]
    public void WriteEnableLastsUntilTheNextCommand()
    {
        var flash = CreateErasedFlash();
        flash.Begin(6);
        Program(flash, 0xfe, 0xa5);
        Assert.True(flash.CaptureState().WriteEnabled);

        flash.Begin(5);
        Assert.False(flash.CaptureState().WriteEnabled);
        Program(flash, 0xfe, 0);
        Assert.Equal(0xa5, flash.Data.Span[0xfe]);
    }

    [Fact]
    public void ResetRetainsConfigurationMaskedStatusAndPendingChanges()
    {
        var flash = new SpiFlash(new byte[SpiFlash.Capacity]);
        flash.Begin(6);
        flash.Begin(0x20);
        Address(flash, 0xfe);
        flash.Begin(6);
        flash.Begin(1);
        flash.Transfer(0xa5);
        flash.Transfer(0xff);
        flash.Reset();
        flash.Begin(0x15);
        Assert.True(flash.Transfer(0) == 0xff, "Reset preserves the second WRSR byte as configuration.");
        flash.Begin(5);
        Assert.True(flash.Transfer(0) == 0xa4, "Reset preserves the first WRSR byte as masked status while clearing write-enable.");
        Assert.True(flash.Dirty, "Reset preserves the pending flash save.");
    }

    [Fact]
    public void ErasingAbsentFlashMarksItDirtyWithoutAllocatingStorage()
    {
        var empty = new SpiFlash();
        empty.Begin(6);
        empty.Begin(0xd8);
        Address(empty, 0x7fffff);
        Assert.True(empty.Dirty && empty.Data.IsEmpty, "Empty flash erase preserves the reference dirty behavior.");
    }

    private static SpiFlash CreateErasedFlash()
    {
        var image = new byte[0x100000];
        Array.Fill(image, (byte)255);
        return new SpiFlash(image);
    }

    private static void Program(SpiFlash flash, uint address, params byte[] values)
    {
        flash.Begin(2);
        Address(flash, address);
        foreach (byte value in values)
        {
            flash.Transfer(value);
        }
    }

    private static void Address(SpiFlash flash, uint address)
    {
        flash.Transfer((byte)(address >> 16));
        flash.Transfer((byte)(address >> 8));
        flash.Transfer((byte)address);
    }
}
