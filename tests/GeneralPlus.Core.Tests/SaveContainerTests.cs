// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class SaveContainerTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OneCompactFileRestoresFlashCheckpointAndOfflineTime(bool reference)
    {
        using var files = new SaveTestFiles();
        byte[] source = File.ReadAllBytes(files.RomPath);
        SpiSession session = files.Load(reference);
        SaveTestFiles.ProgramFlash(session.Machine, 0x1234, 0x42, 0x21);
        SaveTestFiles.ProgramFlash(session.Machine, 0xff000, 0x5a);
        session.Machine.RunFrame();
        session.Machine.Bus.Write(0x123, 0xabcd);
        byte[] checkpoint = session.Machine.CreateCheckpoint();

        files.Save(session);

        Assert.True(new FileInfo(files.SavePath).Length < 65536);
        Assert.Single(Directory.GetFiles(files.DirectoryPath, "*.sav*"));
        Assert.True(File.ReadAllBytes(files.RomPath).AsSpan().SequenceEqual(source));
        SpiSession loaded = files.Load(reference);
        Assert.Equal(0ul, loaded.Machine.Frames);
        Assert.Equal((byte)0x42, loaded.Machine.Bus.Flash.Data.Span[0x1234]);
        Assert.Equal((byte)0x5a, loaded.Machine.Bus.Flash.Data.Span[0xff000]);
        Assert.Equal(25ul, loaded.OfflineSeconds(1025));
        Assert.True(loaded.RestoreSession(), loaded.LastRestoreError);
        Assert.True(checkpoint.AsSpan().SequenceEqual(loaded.Machine.CreateCheckpoint()));
        session.Machine.RunFrame();
        loaded.Machine.RunFrame();
        Assert.True(session.Machine.CreateCheckpoint().AsSpan().SequenceEqual(loaded.Machine.CreateCheckpoint()));
    }

    /// <summary>
    /// The in-memory API reads and writes the same containers as the file API:
    /// a container captured from memory loads from a file and the reverse.
    /// </summary>
    [Fact]
    public void InMemorySessionsShareTheFileContainer()
    {
        using var files = new SaveTestFiles();
        byte[] rom = File.ReadAllBytes(files.RomPath);
        SpiSession session = SpiSession.LoadIndependent(new RomImage(rom), null);
        SaveTestFiles.ProgramFlash(session.Machine, 0x1234, 0x42);
        session.Machine.RunFrame();
        byte[] checkpoint = session.Machine.CreateCheckpoint();

        byte[] container = session.CreateSaveContainer(1000);

        File.WriteAllBytes(files.SavePath, container);
        SpiSession fromFile = files.Load();
        Assert.Equal((byte)0x42, fromFile.Machine.Bus.Flash.Data.Span[0x1234]);
        Assert.True(fromFile.RestoreSession(), fromFile.LastRestoreError);
        Assert.True(checkpoint.AsSpan().SequenceEqual(fromFile.Machine.CreateCheckpoint()));

        File.WriteAllBytes(files.SavePath, fromFile.CreateSaveContainer(2000));
        SpiSession fromMemory = SpiSession.LoadIndependent(new RomImage(rom), File.ReadAllBytes(files.SavePath));
        Assert.Equal(1000ul, fromMemory.OfflineSeconds(3000));
        Assert.True(fromMemory.RestoreSession(), fromMemory.LastRestoreError);
        Assert.True(checkpoint.AsSpan().SequenceEqual(fromMemory.Machine.CreateCheckpoint()));
    }

    /// <summary>A save encoded in slices holds the moment it was taken, whatever the machine does meanwhile.</summary>
    [Fact]
    public void ACapturedSaveIsUnaffectedByTheMachineRunningOn()
    {
        using var files = new SaveTestFiles();
        byte[] rom = File.ReadAllBytes(files.RomPath);
        SpiSession session = SpiSession.LoadIndependent(new RomImage(rom), null);
        SaveTestFiles.ProgramFlash(session.Machine, 0x1234, 0x42);
        session.Machine.RunFrame();
        byte[] checkpoint = session.Machine.CreateCheckpoint();
        byte[] expected = session.CreateSaveContainer(1000);

        SaveCapture capture = session.CaptureSave(1000);
        int slices = 1;
        while (!capture.Advance())
        {
            slices++;
            SaveTestFiles.ProgramFlash(session.Machine, (uint)(0x2000 + slices), 0x24);
            session.Machine.RunFrame();
        }

        Assert.True(slices > 1);
        byte[] container = capture.Finish();
        Assert.Equal(expected, container);
        SpiSession resumed = SpiSession.LoadIndependent(new RomImage(rom), container);
        Assert.True(resumed.RestoreSession(), resumed.LastRestoreError);
        Assert.True(checkpoint.AsSpan().SequenceEqual(resumed.Machine.CreateCheckpoint()));
    }

    /// <summary>Released versions let the clock count past its last value; the time away still counts for such a save.</summary>
    [Fact]
    public void ASaveWithAClockPastItsLastValueStillTellsTheTimeAway()
    {
        using var files = new SaveTestFiles();
        byte[] rom = File.ReadAllBytes(files.RomPath);
        SpiSession session = SpiSession.LoadIndependent(new RomImage(rom), null);
        byte[] rtc = session.Machine.Rtc.ExportPersistentState();
        BinaryPrimitives.WriteUInt64LittleEndian(rtc.AsSpan(256), (1UL << 48) + 7);
        session.Machine.Rtc.ImportPersistentState(rtc);
        byte[] container = SpiSession.CreateSave(rom, session.Machine.Bus.Flash.Data.Span, rtc,
            session.Machine.CreateCheckpoint(), 1000);

        SpiSession loaded = SpiSession.LoadIndependent(new RomImage(rom), container);

        Assert.Equal(25ul, loaded.OfflineSeconds(1025));
        Assert.True(loaded.RestoreSession(), loaded.LastRestoreError);
        Assert.Equal(25ul, loaded.OfflineSeconds(1025));
        Assert.Equal(7ul, loaded.Machine.Rtc.Ticks);
    }

    /// <summary>Containers of release 3.4.0 end their header with the ROM's hash and must keep loading.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AReleasedContainerStillResumes(bool reference)
    {
        using var files = new SaveTestFiles();
        SpiSession session = files.Load(reference);
        SaveTestFiles.ProgramFlash(session.Machine, 0x1234, 0x42);
        session.Machine.RunFrame();
        byte[] checkpoint = session.Machine.CreateCheckpoint();
        files.Save(session);
        ulong? boot = SaveOwner.StoredBootIdentity(files.SavePath, new RomImage(File.ReadAllBytes(files.RomPath)));
        File.WriteAllBytes(files.SavePath, Released(File.ReadAllBytes(files.SavePath)));
        byte[] rom = File.ReadAllBytes(files.RomPath);

        SpiSession loaded = files.Load(reference);

        Assert.Equal((byte)0x42, loaded.Machine.Bus.Flash.Data.Span[0x1234]);
        Assert.Equal(25ul, loaded.OfflineSeconds(1025));
        Assert.True(loaded.RestoreSession(), loaded.LastRestoreError);
        Assert.True(checkpoint.AsSpan().SequenceEqual(loaded.Machine.CreateCheckpoint()));
        Assert.True(SaveOwner.Matches(files.SavePath, SHA256.HashData(rom)));
        Assert.Equal(reference, boot != 0);
        Assert.Equal(boot, SaveOwner.StoredBootIdentity(files.SavePath, new RomImage(rom)));
    }

    /// <summary>The layouts of every release hold the BIOS, which tells how such a save was started.</summary>
    [Theory]
    [InlineData(6)]
    [InlineData(10)]
    [InlineData(11)]
    public void AReleasedCheckpointTellsItsBios(uint layout)
    {
        using var files = new SaveTestFiles();
        byte[] rom = File.ReadAllBytes(files.RomPath);
        SpiSession session = files.Load(reference: true);
        session.Machine.RunFrame();
        byte[] rtc = session.Machine.Rtc.ExportPersistentState();
        ReadOnlySpan<byte> flash = session.Machine.Bus.Flash.Data.Span;
        files.Save(session);
        ulong? expected = SaveOwner.StoredBootIdentity(files.SavePath, new RomImage(rom));

        File.WriteAllBytes(files.SavePath, Released(SpiSession.CreateSave(rom, flash, rtc, session.Machine.CreateCheckpoint(layout), 1000)));
        Assert.NotNull(expected);
        Assert.NotEqual(0ul, expected);
        Assert.Equal(expected, SaveOwner.StoredBootIdentity(files.SavePath, new RomImage(rom)));

        File.WriteAllBytes(files.SavePath, Released(SpiSession.CreateSave(rom, flash, rtc, [], 1000)));
        Assert.Null(SaveOwner.StoredBootIdentity(files.SavePath, new RomImage(rom)));
    }

    // The version 2 layout: a 72-byte header, then the same payload.
    private static byte[] Released(byte[] container)
    {
        byte[] file = [.. container[..72], .. container[80..^32]];
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(8), 2);
        return [.. file, .. SHA256.HashData(file)];
    }

    [Fact]
    public void InMemoryContainersForAnotherGameAreRefused()
    {
        using var files = new SaveTestFiles();
        byte[] rom = File.ReadAllBytes(files.RomPath);
        byte[] container = SpiSession.LoadIndependent(new RomImage(rom), null).CreateSaveContainer(1000);
        byte[] otherRom = (byte[])rom.Clone();
        otherRom[^1] ^= 0xff;

        Assert.Throws<InvalidDataException>(() => SpiSession.LoadIndependent(new RomImage(otherRom), container));
    }

    [Fact]
    public void UnmodifiedFlashIsNotStoredAndRevertedSectorsDisappear()
    {
        using var files = new SaveTestFiles();
        SpiSession session = files.Load();
        files.SaveStorage(session);
        Assert.True(new FileInfo(files.SavePath).Length < 1024);
        Assert.False(files.Load().RestoreSession());
        SaveTestFiles.ProgramFlash(session.Machine, 0x1234, 0);
        files.SaveStorage(session);
        Assert.Equal(1, BinaryPrimitives.ReadInt32LittleEndian(File.ReadAllBytes(files.SavePath).AsSpan(20)));
        session.Machine.Bus.Flash.Begin(6);
        session.Machine.Bus.Flash.Begin(0x20);
        session.Machine.Bus.Flash.Transfer(0);
        session.Machine.Bus.Flash.Transfer(0x12);
        session.Machine.Bus.Flash.Transfer(0x34);

        files.SaveStorage(session);

        Assert.Equal(0, BinaryPrimitives.ReadInt32LittleEndian(File.ReadAllBytes(files.SavePath).AsSpan(20)));
        Assert.Equal((byte)255, files.Load().Machine.Bus.Flash.Data.Span[0x1234]);
    }

    [Fact]
    public void WrongOriginalRomIsRejectedEvenWhenItsLengthMatches()
    {
        using var files = new SaveTestFiles();
        files.Save(files.Load());
        byte[] changed = File.ReadAllBytes(files.RomPath);
        changed[0x2000] ^= 1;
        File.WriteAllBytes(files.RomPath, changed);

        var error = Assert.Throws<InvalidDataException>(() => files.Load());

        Assert.Contains("original ROM", error.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    [InlineData(24)]
    [InlineData(72)]
    [InlineData(80)]
    public void CorruptContainerIsRejected(int offset)
    {
        using var files = new SaveTestFiles();
        files.Save(files.Load());
        byte[] bytes = File.ReadAllBytes(files.SavePath);
        bytes[offset] ^= 0xff;
        File.WriteAllBytes(files.SavePath, bytes);

        Assert.Throws<InvalidDataException>(() => files.Load());
    }

    [Theory]
    [InlineData(8, 1)]
    [InlineData(8, 4)]
    [InlineData(16, 512)]
    [InlineData(20, -1)]
    [InlineData(32, int.MaxValue)]
    [InlineData(36, int.MaxValue)]
    public void InvalidMetadataIsRejectedEvenWithAValidChecksum(int offset, int value)
    {
        using var files = new SaveTestFiles();
        files.Save(files.Load());
        byte[] bytes = File.ReadAllBytes(files.SavePath);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset), value);
        SHA256.HashData(bytes.AsSpan(0, bytes.Length - 32)).CopyTo(bytes.AsSpan(bytes.Length - 32));
        File.WriteAllBytes(files.SavePath, bytes);

        Assert.Throws<InvalidDataException>(() => files.Load());
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(256)]
    public void InvalidSectorIndexIsRejectedAfterDecompression(int sector)
    {
        using var files = new SaveTestFiles();
        SpiSession session = files.Load();
        SaveTestFiles.ProgramFlash(session.Machine, 0x1234, 0);
        files.SaveStorage(session);
        byte[] file = File.ReadAllBytes(files.SavePath);
        using var payload = new MemoryStream();
        using (var input = new MemoryStream(file, 80, file.Length - 80 - 32))
        using (var decoder = new DeflateStream(input, CompressionMode.Decompress))
        {
            decoder.CopyTo(payload);
        }
        byte[] bytes = payload.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(264), sector);
        using var rewritten = new MemoryStream();
        rewritten.Write(file.AsSpan(0, 80));
        using (var encoder = new DeflateStream(rewritten, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            encoder.Write(bytes);
        }
        rewritten.Write(SHA256.HashData(rewritten.ToArray()));
        File.WriteAllBytes(files.SavePath, rewritten.ToArray());

        Assert.Throws<InvalidDataException>(() => files.Load());
    }

    [Fact]
    public void ASaveWithAnImpossibleTimeIsRefused()
    {
        using var files = new SaveTestFiles();
        SpiSession session = files.Load();

        Assert.Throws<InvalidDataException>(() => session.CreateSaveContainer(-1));
    }

    /// <summary>Saves finishing in another order than they were taken each hold their own moment and leave the session alone.</summary>
    [Fact]
    public void SavesMayFinishInAnyOrder()
    {
        using var files = new SaveTestFiles();
        SpiSession opened = files.Load();
        opened.Machine.RunFrame();
        files.Save(opened);
        SpiSession session = files.Load();
        SaveCapture first = session.CaptureSave(2000);
        session.Machine.RunFrame();
        session.Machine.RunFrame();
        session.Machine.RunFrame();
        SaveCapture second = session.CaptureSave(3000);

        byte[] later = second.Finish();
        byte[] earlier = first.Finish();

        Assert.Equal(0ul, FramesIn(earlier));
        Assert.Equal(3ul, FramesIn(later));
        Assert.True(session.RestoreSession(), session.LastRestoreError);
        Assert.Equal(1ul, session.Machine.Frames);

        ulong FramesIn(byte[] container)
        {
            SpiSession resumed = SpiSession.LoadIndependent(new RomImage(File.ReadAllBytes(files.RomPath)), container);
            Assert.True(resumed.RestoreSession(), resumed.LastRestoreError);
            return resumed.Machine.Frames;
        }
    }

    [Fact]
    public void AFailedReplacementLeavesNoTemporaryFiles()
    {
        using var files = new SaveTestFiles();
        Directory.CreateDirectory(files.SavePath);
        SpiSession session = files.Load();
        int count = Directory.GetFiles(files.DirectoryPath).Length;

        Exception? error = Record.Exception(() => files.Save(session));

        Assert.True(error is IOException or UnauthorizedAccessException);
        Assert.Equal(count, Directory.GetFiles(files.DirectoryPath).Length);
    }

    [Fact]
    public void ARomIsNotTakenForASave()
    {
        using var files = new SaveTestFiles();

        Assert.Throws<InvalidDataException>(() => SpiSession.LoadIndependent(files.RomPath, files.RomPath));
    }
}
