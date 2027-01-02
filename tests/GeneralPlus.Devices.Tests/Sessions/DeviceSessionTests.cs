// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Security.Cryptography;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Storage;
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
            ("gpl951xx/basic.json", """
            {"id":"basic","name":"Basic","isDefault":true,
             "buttons":{"A":[{"port":"A","bit":0,"activeLow":true}]}}
            """),
            ("gpl951xx/wide.json", $$$"""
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
        File.WriteAllBytes(save, opened.CreateSaveContainer(1000));

        DeviceSession resumed = DeviceSession.OpenFile(catalog, "auto", rom, boot, save, CheckpointPolicy.Strict);
        Assert.True(resumed.Resumed);
        Assert.Equal(1ul, resumed.SpiSession.Machine.Frames);
        Assert.Equal(25ul, resumed.SpiSession.OfflineSeconds(1025));
        Assert.Throws<InvalidDataException>(() => DeviceSession.OpenFile(catalog, "auto", rom, boot, rom));
        Assert.Equal(image, File.ReadAllBytes(rom));
    }

    // The image keeps the save of the device it was read from; a new game must not start from it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADumpedSaveIsErasedUntilThePlayerHasTheirOwn(bool inFile)
    {
        const int offset = 0x6000;
        byte[] image = Cartridge();
        image.AsSpan(offset - 1, 0x2002).Fill(0x5a);
        byte[] source = [.. image];
        DeviceProfileCatalog catalog = DumpedSaveProfiles(image, offset);
        using var directory = new PersistenceTestDirectory();
        string rom = Path.Combine(directory.Path, "board.bin");
        string path = Path.Combine(directory.Path, "board.sav");
        File.WriteAllBytes(rom, image);

        DeviceSession fresh = Open("dumped", null);
        ReadOnlySpan<byte> flash = fresh.SpiSession.Machine.Bus.Flash.Data.Span;
        Assert.False(fresh.SpiSession.HasSave);
        Assert.True(flash.Slice(offset, 0x2000).IndexOfAnyExcept(byte.MaxValue) < 0, "The dumped save is gone.");
        Assert.Equal(0x5a, flash[offset - 1]);
        Assert.Equal(0x5a, flash[offset + 0x2000]);
        Assert.Equal(source, image);

        // What the firmware writes there afterwards belongs to the player and comes back.
        SpiFlash chip = fresh.SpiSession.Machine.Bus.Flash;
        chip.Begin(6);
        chip.Begin(2);
        chip.Transfer(0);
        chip.Transfer(offset >> 8);
        chip.Transfer(0);
        chip.Transfer(0x21);
        fresh.SpiSession.Machine.RunFrame();
        byte[] save = fresh.CreateSaveContainer(1000);
        DeviceSession resumed = Open("dumped", save);
        Assert.True(resumed.SpiSession.HasSave);
        Assert.True(resumed.Resumed);
        Assert.Equal(0x21, resumed.SpiSession.Machine.Bus.Flash.Data.Span[offset]);
        Assert.Equal(source, File.ReadAllBytes(rom));

        DeviceSession Open(string profile, byte[]? container)
        {
            if (!inFile)
            {
                return DeviceSession.Open(new RomImage(image), catalog.Resolve(new RomImage(image), profile), container);
            }
            if (container is not null)
            {
                File.WriteAllBytes(path, container);
            }
            return DeviceSession.OpenFile(catalog, profile, rom, null, path);
        }
    }

    // Controls chosen by hand say nothing about what another image holds at that address.
    [Fact]
    public void ADumpedSaveIsOnlyErasedInTheImagesTheProfileNames()
    {
        const int offset = 0x6000;
        byte[] named = Cartridge();
        byte[] other = Cartridge();
        other.AsSpan(offset, 0x2000).Fill(0x5a);
        DeviceProfileCatalog catalog = DumpedSaveProfiles(named, offset);
        DeviceSession session = DeviceSession.Open(new RomImage(other), catalog.Resolve(new RomImage(other), "dumped"), null);
        Assert.Equal(other, session.SpiSession.Machine.Bus.Flash.Data.ToArray());
    }

    // Versions of one game share a profile but not necessarily the place of their save.
    [Fact]
    public void ADumpedSaveCanBelongToSomeOfTheProfilesImages()
    {
        const int offset = 0x6000;
        byte[] used = Cartridge();
        used.AsSpan(offset, 0x2000).Fill(0x5a);
        byte[] other = Cartridge();
        other.AsSpan(offset, 0x2000).Fill(0xa5);
        DeviceProfileCatalog catalog = DumpedSaveProfiles([used, other], [used], offset);
        ReadOnlySpan<byte> erased = DeviceSession.Open(new RomImage(used), catalog.ResolveOrDefault(new RomImage(used), "auto"), null).SpiSession.Machine.Bus.Flash.Data.Span;
        Assert.True(erased.Slice(offset, 0x2000).IndexOfAnyExcept(byte.MaxValue) < 0, "The dumped save is gone.");
        DeviceSession kept = DeviceSession.Open(new RomImage(other), catalog.ResolveOrDefault(new RomImage(other), "auto"), null);
        Assert.Equal(other, kept.SpiSession.Machine.Bus.Flash.Data.ToArray());
    }

    [Fact]
    public void ADumpedSaveOnlyNamesImagesOfItsProfile()
    {
        byte[] stranger = Cartridge();
        stranger[0x6000] ^= 1;
        Assert.Throws<InvalidDataException>(() => DumpedSaveProfiles([Cartridge()], [stranger], 0x6000));
    }

    [Theory]
    [InlineData(0x6001, 0x1000)]
    [InlineData(-0x1000, 0x1000)]
    [InlineData(0x6000, 0)]
    [InlineData(0x6000, 0x800)]
    public void ADumpedSaveCoversWholeSectors(int offset, int length)
    {
        Assert.Throws<InvalidDataException>(() => DumpedSaveProfiles(Cartridge(), offset, length));
    }

    private static DeviceProfileCatalog DumpedSaveProfiles(byte[] image, int offset, int length = 0x2000)
    {
        return DumpedSaveProfiles([image], [], offset, length);
    }

    private static DeviceProfileCatalog DumpedSaveProfiles(byte[][] images, byte[][] used, int offset, int length = 0x2000)
    {
        return DeviceProfileCatalog.Load([("gpl951xx/dumped.json", $$$"""
            {"id":"dumped","name":"Dumped","isDefault":true,"romSha1":[{{{Fingerprints(images)}}}],
             "dumpedSave":{"romSha1":[{{{Fingerprints(used)}}}],"offset":{{{offset}}},"length":{{{length}}}},
             "buttons":{"A":[{"port":"A","bit":0,"activeLow":true}]}}
            """)]);
    }

    private static string Fingerprints(byte[][] images)
    {
        return string.Join(',', images.Select(image => $"\"{Convert.ToHexString(SHA1.HashData(image))}\""));
    }

    [Fact]
    public void ChangingBoardsRestartsFirmwareButKeepsFlashAndClock()
    {
        byte[] image = Cartridge();
        var catalog = Profiles(image);
        var wide = catalog.ResolveOrDefault(new RomImage(image), "auto");
        var basic = catalog.Resolve(new RomImage(image), "basic");
        var original = DeviceSession.Open(new RomImage(image), wide, null).SpiSession;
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

        Assert.Throws<InvalidDataException>(() => DeviceSession.Open(new RomImage(image), basic, save, CheckpointPolicy.Strict));
        var restarted = DeviceSession.Open(new RomImage(image), basic, save);
        Assert.False(restarted.Resumed);
        Assert.Equal(0ul, restarted.SpiSession.Machine.Frames);
        Assert.False(restarted.SpiSession.Machine.UsesExternalLcd);
        Assert.Equal(basic.Definition.HardwareIdentity, restarted.SpiSession.Machine.BoardIdentity);
        Assert.Equal(0x5a, restarted.SpiSession.Machine.Bus.Flash.Data.Span[0x10000]);
        Assert.Equal(original.Machine.Rtc.Ticks, restarted.SpiSession.Machine.Rtc.Ticks);

        Assert.True(DeviceSession.Open(new RomImage(image), wide, save, CheckpointPolicy.RequireResume).Resumed);
        var cold = DeviceSession.Open(new RomImage(image), wide, save, CheckpointPolicy.ColdBoot);
        Assert.False(cold.Resumed);
        Assert.Equal(0ul, cold.SpiSession.Machine.Frames);
        Assert.Equal(0x5a, cold.SpiSession.Machine.Bus.Flash.Data.Span[0x10000]);
        Assert.Throws<InvalidDataException>(() => DeviceSession.Open(new RomImage(image), wide, null, CheckpointPolicy.RequireResume));
    }

    [Fact]
    public void UnknownHeaderCannotBeBootedByProvidingAProfile()
    {
        var controls = Profiles(Cartridge()).Fallback;
        Assert.Throws<NotSupportedException>(() => DeviceSession.Open(new RomImage([]), controls, null));
    }
}
