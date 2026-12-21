// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Security.Cryptography;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Devices.Tests.Sessions;

public sealed class DeviceSessionTests
{
    private static byte[] Cartridge()
    {
        var image = new byte[0x100000];
        Array.Fill(image, byte.MaxValue);
        "GP-SPIF-HEADER--0123456789abcdef"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(0x7c), 0x9040);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(0x80), 0xee41);
        return image;
    }

    private static DeviceProfileCatalog Profiles(byte[] image)
    {
        string fingerprint = Convert.ToHexString(SHA1.HashData(image));
        return DeviceProfileCatalog.Load([
            ("basic.json", """
            {"id":"basic","name":"Basic","isDefault":true,
             "buttons":{"A":[{"port":"A","bit":0,"activeLow":true}]}}
            """),
            ("wide.json", $$$"""
            {"id":"wide","name":"Wide","romSha1":["{{{fingerprint}}}"],
             "buttons":{"A":[{"port":"A","bit":1,"activeLow":true}]},
             "display":{"externalLcd":true,"width":160,"height":128}}
            """)]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FileSessionsIdentifyTheBoardAndResumeWithEitherBootMode(bool reference)
    {
        using var directory = new PersistenceTestDirectory();
        string rom = Path.Combine(directory.Path, "board.bin");
        string save = Path.Combine(directory.Path, "board.sav");
        string? boot = null;
        if (reference)
        {
            boot = Path.Combine(directory.Path, "boot.bin");
            var bios = new byte[MemoryBus.BootRomSize];
            BinaryPrimitives.WriteUInt16LittleEndian(bios, 0xee41);
            BinaryPrimitives.WriteUInt16LittleEndian(bios.AsSpan(bios.Length - 2), 0x8000);
            File.WriteAllBytes(boot, bios);
        }
        byte[] image = Cartridge();
        File.WriteAllBytes(rom, image);
        var catalog = Profiles(image);
        DeviceSession opened = DeviceSession.OpenFile(catalog, "auto", rom, boot, save);
        Assert.False(opened.Resumed);
        Assert.Equal("wide", opened.Controls.Id);
        Assert.Equal(reference ? BootMode.ReferenceRom : BootMode.Independent, opened.SpiSession.Machine.BootMode);
        Assert.Equal(160, opened.SpiSession.Machine.PixelWidth);
        opened.SpiSession.Machine.RunFrame();
        opened.SpiSession.SaveSession(1000);

        DeviceSession resumed = DeviceSession.OpenFile(catalog, "auto", rom, boot, save, CheckpointPolicy.Strict);
        Assert.True(resumed.Resumed);
        Assert.Equal(1ul, resumed.SpiSession.Machine.Frames);
        Assert.Equal(25ul, resumed.SpiSession.OfflineSeconds(1025));
        Assert.Throws<ArgumentException>(() => DeviceSession.OpenFile(catalog, "auto", rom, boot, rom));
        Assert.Equal(image, File.ReadAllBytes(rom));
    }

    [Fact]
    public void ChangingBoardsRestartsFirmwareButKeepsFlashAndClock()
    {
        byte[] image = Cartridge();
        var catalog = Profiles(image);
        var wide = catalog.Resolve(image, "auto");
        var basic = catalog.Resolve(image, "basic");
        var original = DeviceSession.Open(image, wide, null).SpiSession;
        original.Machine.RunFrame();
        original.Machine.AdvanceRtcSeconds(60);
        var flash = original.Machine.Bus.Flash;
        flash.Begin(6);
        flash.Begin(2);
        flash.Transfer(1);
        flash.Transfer(0);
        flash.Transfer(0);
        flash.Transfer(0x5a);
        flash.Begin(0);
        byte[] save = original.CreateSaveContainer(1000);

        Assert.Throws<InvalidDataException>(() => DeviceSession.Open(image, basic, save, CheckpointPolicy.Strict));
        var restarted = DeviceSession.Open(image, basic, save);
        Assert.False(restarted.Resumed);
        Assert.Equal(0ul, restarted.SpiSession.Machine.Frames);
        Assert.False(restarted.SpiSession.Machine.UsesExternalLcd);
        Assert.Equal(basic.Definition.HardwareIdentity, restarted.SpiSession.Machine.BoardIdentity);
        Assert.Equal(0x5a, restarted.SpiSession.Machine.Bus.Flash.Data.Span[0x10000]);
        Assert.Equal(original.Machine.Rtc.Ticks, restarted.SpiSession.Machine.Rtc.Ticks);

        Assert.True(DeviceSession.Open(image, wide, save, CheckpointPolicy.RequireResume).Resumed);
        var cold = DeviceSession.Open(image, wide, save, CheckpointPolicy.ColdBoot);
        Assert.False(cold.Resumed);
        Assert.Equal(0ul, cold.SpiSession.Machine.Frames);
        Assert.Equal(0x5a, cold.SpiSession.Machine.Bus.Flash.Data.Span[0x10000]);
        Assert.Throws<InvalidDataException>(() => DeviceSession.Open(image, wide, null, CheckpointPolicy.RequireResume));
    }

    [Fact]
    public void UnsupportedChipIsRejectedBeforeAttemptingBoot()
    {
        var controls = new HandheldControls(new DeviceProfile { Soc = "unknown" });
        Assert.Throws<NotSupportedException>(() => DeviceSession.Open([], controls, null));
    }
}
