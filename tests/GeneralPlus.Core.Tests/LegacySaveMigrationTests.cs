// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using GeneralPlus.Core.Storage;
using GeneralPlus.SaveMigration;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class LegacySaveMigrationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MigrationPreservesResumeFlashRtcAndOriginalTimestamp(bool reference)
    {
        using var files = new SaveTestFiles();
        SpiSession original = files.Load(reference);
        SaveTestFiles.ProgramFlash(original.Machine, 0x1234, 0x42);
        original.Machine.RunFrame();
        original.Machine.Bus.Write(0x123, 0x5678);
        LegacySaveFixture.Write(original.Machine, files.SavePath, 1000);
        var backups = Directory.GetFiles(files.DirectoryPath).ToDictionary(path => path, File.ReadAllBytes);
        string outputDirectory = Path.Combine(files.DirectoryPath, "migrated");
        string output = Path.Combine(outputDirectory, "progress.sav");

        LegacySaveMigration.Migrate(files.RomPath, files.SavePath, output, reference ? files.BootPath : null);

        Assert.Single(Directory.GetFiles(outputDirectory));
        Assert.True(new FileInfo(output).Length < 65536);
        SpiSession migrated = files.Load(reference, output);
        Assert.Equal(25ul, migrated.OfflineSeconds(1025));
        Assert.True(migrated.RestoreSession(), migrated.LastRestoreError);
        Assert.True(original.Machine.CreateCheckpoint().AsSpan().SequenceEqual(migrated.Machine.CreateCheckpoint()));
        foreach ((string path, byte[] bytes) in backups)
        {
            Assert.True(bytes.AsSpan().SequenceEqual(File.ReadAllBytes(path)), path);
        }
    }

    [Fact]
    public void MissingOptionalSidecarsProduceAFlashOnlySaveWithoutInventingTime()
    {
        using var files = new SaveTestFiles();
        SpiSession original = files.Load();
        SaveTestFiles.ProgramFlash(original.Machine, 0x1234, 0x42);
        File.WriteAllBytes(files.SavePath, original.Machine.Bus.Flash.Data.ToArray());
        string output = Path.Combine(files.DirectoryPath, "migrated.sav");

        LegacySaveMigration.Migrate(files.RomPath, files.SavePath, output);

        SpiSession migrated = files.Load(savePath: output);
        Assert.Equal((byte)0x42, migrated.Machine.Bus.Flash.Data.Span[0x1234]);
        Assert.False(migrated.RestoreSession());
        Assert.Null(migrated.OfflineSeconds(1025));
    }

    [Fact]
    public void RtcAndResumeOnlyLegacySaveCanBeMigrated()
    {
        using var files = new SaveTestFiles();
        SpiSession original = files.Load();
        original.Machine.RunFrame();
        LegacySaveFixture.Write(original.Machine, files.SavePath, 1000);
        File.Delete(files.SavePath);
        string output = Path.Combine(files.DirectoryPath, "migrated.sav");

        LegacySaveMigration.Migrate(files.RomPath, files.SavePath, output);

        SpiSession migrated = files.Load(savePath: output);
        Assert.True(migrated.RestoreSession());
        Assert.Equal(1ul, migrated.Machine.Frames);
        Assert.Equal(25ul, migrated.OfflineSeconds(1025));
    }

    [Fact]
    public void ACheckpointSuppliesTheClockStateWhenItsFileIsMissing()
    {
        using var files = new SaveTestFiles();
        SpiSession original = files.Load();
        original.Machine.RunFrame();
        LegacySaveFixture.Write(original.Machine, files.SavePath, 1000);
        File.Delete(files.SavePath + ".rtc");
        string output = Path.Combine(files.DirectoryPath, "migrated.sav");

        LegacySaveMigration.Migrate(files.RomPath, files.SavePath, output);

        SpiSession migrated = files.Load(savePath: output);
        Assert.Equal(25ul, migrated.OfflineSeconds(1025));
        Assert.True(migrated.RestoreSession(), migrated.LastRestoreError);
    }

    [Fact]
    public void ExistingDestinationIsNotOverwritten()
    {
        using var files = new SaveTestFiles();
        LegacySaveFixture.Write(files.Load().Machine, files.SavePath, 1000);
        string output = Path.Combine(files.DirectoryPath, "existing.sav");
        File.WriteAllText(output, "keep me");

        Assert.Throws<IOException>(() => LegacySaveMigration.Migrate(files.RomPath, files.SavePath, output));
        Assert.Equal("keep me", File.ReadAllText(output));
    }

    [Theory]
    [InlineData("")]
    [InlineData(".rtc")]
    [InlineData(".clock")]
    [InlineData(".resume")]
    public void MigrationCannotReplaceAnySourceSaveFile(string suffix)
    {
        using var files = new SaveTestFiles();
        LegacySaveFixture.Write(files.Load().Machine, files.SavePath, 1000);

        Assert.Throws<ArgumentException>(() => LegacySaveMigration.Migrate(files.RomPath, files.SavePath, files.SavePath + suffix));
    }

    [Fact]
    public void CorruptResumeOrClockFailsWithoutCreatingOutput()
    {
        using var files = new SaveTestFiles();
        LegacySaveFixture.Write(files.Load().Machine, files.SavePath, 1000);
        string output = Path.Combine(files.DirectoryPath, "migrated.sav");
        byte[] checkpoint = File.ReadAllBytes(files.SavePath + ".resume");
        checkpoint[^1] ^= 1;
        File.WriteAllBytes(files.SavePath + ".resume", checkpoint);

        Assert.Throws<InvalidDataException>(() => LegacySaveMigration.Migrate(files.RomPath, files.SavePath, output));
        Assert.False(File.Exists(output));
        File.Delete(files.SavePath + ".resume");
        File.WriteAllBytes(files.SavePath + ".clock", [1]);
        Assert.Throws<InvalidDataException>(() => LegacySaveMigration.Migrate(files.RomPath, files.SavePath, output));
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void EmptyCheckpointIsNotSilentlyDiscarded()
    {
        using var files = new SaveTestFiles();
        LegacySaveFixture.Write(files.Load().Machine, files.SavePath, 1000);
        File.WriteAllBytes(files.SavePath + ".resume", []);
        string output = Path.Combine(files.DirectoryPath, "migrated.sav");

        Assert.Throws<InvalidDataException>(() => LegacySaveMigration.Migrate(files.RomPath, files.SavePath, output));
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void ConflictingRtcAndCheckpointCannotSilentlyDiscardClockState()
    {
        using var files = new SaveTestFiles();
        SpiSession session = files.Load();
        session.Machine.RunFrame();
        LegacySaveFixture.Write(session.Machine, files.SavePath, null);
        session.Machine.AdvanceRtcSeconds(60);
        File.WriteAllBytes(files.SavePath + ".rtc", session.Machine.Rtc.ExportPersistentState());
        string output = Path.Combine(files.DirectoryPath, "migrated.sav");

        Assert.Throws<InvalidDataException>(() => LegacySaveMigration.Migrate(files.RomPath, files.SavePath, output));
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void TheEmulatorRefusesOlderFormatsInsteadOfStartingFresh()
    {
        using var files = new SaveTestFiles();
        SpiSession original = files.Load();
        original.Machine.RunFrame();
        LegacySaveFixture.Write(original.Machine, files.SavePath, 1000);
        var legacy = Directory.GetFiles(files.DirectoryPath).ToDictionary(path => path, File.ReadAllBytes);

        Assert.Throws<InvalidDataException>(() => files.Load());

        foreach ((string path, byte[] bytes) in legacy)
        {
            Assert.True(bytes.AsSpan().SequenceEqual(File.ReadAllBytes(path)), path);
        }
        string current = Path.Combine(files.DirectoryPath, "current.sav");
        files.Load(savePath: current).SaveSession(1000);
        string version1 = Path.Combine(files.DirectoryPath, "version1.sav");
        File.WriteAllBytes(version1, ToVersion1(File.ReadAllBytes(current)));
        Assert.Throws<InvalidDataException>(() => files.Load(savePath: version1));
    }

    [Fact]
    public void Version1ContainerMigratesToTheCurrentFormat()
    {
        using var files = new SaveTestFiles();
        SpiSession original = files.Load();
        SaveTestFiles.ProgramFlash(original.Machine, 0x1234, 0x42);
        original.Machine.RunFrame();
        original.SaveSession(1000);
        byte[] version1 = ToVersion1(File.ReadAllBytes(files.SavePath));
        File.WriteAllBytes(files.SavePath, version1);
        string output = Path.Combine(files.DirectoryPath, "migrated.sav");

        Version1Container.Convert(files.RomPath, files.SavePath, output);

        Assert.True(version1.AsSpan().SequenceEqual(File.ReadAllBytes(files.SavePath)));
        SpiSession migrated = files.Load(savePath: output);
        Assert.Equal((byte)0x42, migrated.Machine.Bus.Flash.Data.Span[0x1234]);
        Assert.Equal(25ul, migrated.OfflineSeconds(1025));
        Assert.True(migrated.RestoreSession(), migrated.LastRestoreError);
        Assert.True(original.Machine.CreateCheckpoint().AsSpan().SequenceEqual(migrated.Machine.CreateCheckpoint()));
    }

    [Fact]
    public void MigrationRejectsUnrelatedCheckpointAndCurrentInput()
    {
        using var files = new SaveTestFiles();
        LegacySaveFixture.Write(files.Load(reference: true).Machine, files.SavePath, 1000);
        string output = Path.Combine(files.DirectoryPath, "migrated.sav");

        Assert.Throws<InvalidDataException>(() => LegacySaveMigration.Migrate(files.RomPath, files.SavePath, output));
        Assert.False(File.Exists(output));
        string current = Path.Combine(files.DirectoryPath, "current.sav");
        files.Load(reference: true, current).SaveSession(1000);
        Assert.Throws<InvalidDataException>(() => LegacySaveMigration.Migrate(files.RomPath, current, output));
    }

    /// <summary>A current container rewritten as version 1: the same payload compressed with Brotli.</summary>
    private static byte[] ToVersion1(byte[] container)
    {
        const int headerSize = 80;
        const int version1HeaderSize = 72;
        const int digestSize = 32;
        using var payload = new MemoryStream();
        using (var input = new MemoryStream(container, headerSize, container.Length - headerSize - digestSize))
        using (var decoder = new DeflateStream(input, CompressionMode.Decompress))
        {
            decoder.CopyTo(payload);
        }
        using var rewritten = new MemoryStream();
        rewritten.Write(container.AsSpan(0, version1HeaderSize));
        using (var encoder = new BrotliStream(rewritten, CompressionLevel.Optimal, leaveOpen: true))
        {
            payload.Position = 0;
            payload.CopyTo(encoder);
        }
        byte[] bytes = rewritten.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), 1);
        return [.. bytes, .. SHA256.HashData(bytes)];
    }
}
