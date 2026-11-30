// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;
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
        PersistentSession original = files.Load(reference);
        SaveTestFiles.ProgramFlash(original.Machine, 0x1234, 0x42);
        original.Machine.RunFrame();
        original.Machine.Bus.Write(0x123, 0x5678);
        LegacySaveFixture.Write(original.Machine, files.SavePath, 1000);
        var backups = Directory.GetFiles(files.DirectoryPath).ToDictionary(path => path, File.ReadAllBytes);
        string output = Path.Combine(files.DirectoryPath, "migrated", "progress.sav");

        LegacySaveMigration.Migrate(files.RomPath, files.SavePath, output, reference ? files.BootPath : null);

        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(output)!));
        Assert.True(new FileInfo(output).Length < 65536);
        PersistentSession migrated = files.Load(reference, output);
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
        PersistentSession original = files.Load();
        SaveTestFiles.ProgramFlash(original.Machine, 0x1234, 0x42);
        File.WriteAllBytes(files.SavePath, original.Machine.Bus.Flash.Data.ToArray());
        string output = Path.Combine(files.DirectoryPath, "migrated.sav");

        LegacySaveMigration.Migrate(files.RomPath, files.SavePath, output);

        PersistentSession migrated = files.Load(savePath: output);
        Assert.Equal((byte)0x42, migrated.Machine.Bus.Flash.Data.Span[0x1234]);
        Assert.False(migrated.RestoreSession());
        Assert.Null(migrated.OfflineSeconds(1025));
    }

    [Fact]
    public void RtcAndResumeOnlyLegacySaveCanBeMigrated()
    {
        using var files = new SaveTestFiles();
        PersistentSession original = files.Load();
        original.Machine.RunFrame();
        LegacySaveFixture.Write(original.Machine, files.SavePath, 1000);
        File.Delete(files.SavePath);
        string output = Path.Combine(files.DirectoryPath, "migrated.sav");

        LegacySaveMigration.Migrate(files.RomPath, files.SavePath, output);

        PersistentSession migrated = files.Load(savePath: output);
        Assert.True(migrated.RestoreSession());
        Assert.Equal(1ul, migrated.Machine.Frames);
        Assert.Equal(25ul, migrated.OfflineSeconds(1025));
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
        PersistentSession session = files.Load();
        session.Machine.RunFrame();
        LegacySaveFixture.Write(session.Machine, files.SavePath, null);
        session.Machine.AdvanceRtcSeconds(60);
        File.WriteAllBytes(files.SavePath + ".rtc", session.Machine.Rtc.ExportPersistentState());
        string output = Path.Combine(files.DirectoryPath, "migrated.sav");

        Assert.Throws<InvalidDataException>(() => LegacySaveMigration.Migrate(files.RomPath, files.SavePath, output));
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void LegacySaveLoadsAndNextSaveWritesContainerWhilePreservingSidecars()
    {
        using var files = new SaveTestFiles();
        PersistentSession original = files.Load();
        original.Machine.RunFrame();
        LegacySaveFixture.Write(original.Machine, files.SavePath, 1000);
        byte[] oldResume = File.ReadAllBytes(files.SavePath + ".resume");
        PersistentSession loaded = files.Load();
        Assert.True(loaded.RestoreSession());

        loaded.SaveSession(2000);

        Assert.True(new FileInfo(files.SavePath).Length < 65536);
        Assert.True(oldResume.AsSpan().SequenceEqual(File.ReadAllBytes(files.SavePath + ".resume")));
        Assert.Equal(25ul, files.Load().OfflineSeconds(2025));
    }

    [Fact]
    public void MigrationRejectsUnrelatedCheckpointAndAlreadyCompactInput()
    {
        using var files = new SaveTestFiles();
        LegacySaveFixture.Write(files.Load(reference: true).Machine, files.SavePath, 1000);
        string output = Path.Combine(files.DirectoryPath, "migrated.sav");

        Assert.Throws<InvalidDataException>(() => LegacySaveMigration.Migrate(files.RomPath, files.SavePath, output));
        Assert.False(File.Exists(output));
        files.Load(reference: true).SaveSession(1000);
        Assert.Throws<InvalidDataException>(() => LegacySaveMigration.Migrate(files.RomPath, files.SavePath, output));
    }
}
