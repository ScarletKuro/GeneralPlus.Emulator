// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices.Profiles;
using Xunit;

namespace GeneralPlus.Hosting.Tests;

/// <summary>An import that stops halfway loses no save.</summary>
public sealed class LocalSessionImportTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("session-import-").FullName;
    private readonly byte[] _rom = Rom();

    private string SavePath => Path.Combine(_directory, "game.sav");

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public void AnImportStoppedBeforeReplacingTheSaveIsDropped()
    {
        byte[] running = SaveMarker.Create(_rom, 1);
        File.WriteAllBytes(SavePath, running);
        File.WriteAllBytes(SavePath + ".bak.new", running);
        File.WriteAllBytes(SavePath + ".bak", SaveMarker.Create(_rom, 2));

        CheckAfterOpening(current: 1, previous: 2);
    }

    [Fact]
    public void AnImportStoppedAfterReplacingTheSaveIsCompleted()
    {
        byte[] restored = SaveMarker.Create(_rom, 2);
        File.WriteAllBytes(SavePath, restored);
        File.WriteAllBytes(SavePath + ".bak.new", SaveMarker.Create(_rom, 1));
        File.WriteAllBytes(SavePath + ".bak", restored);

        CheckAfterOpening(current: 2, previous: 1);
    }

    [Fact]
    public void AnImportWhosePreviousSaveCannotBeKeptIsUndone()
    {
        File.WriteAllBytes(SavePath, SaveMarker.Create(_rom, 1));
        LocalSession running = Open();
        // A directory in its place makes keeping the previous save fail.
        Directory.CreateDirectory(SavePath + ".bak");

        Assert.ThrowsAny<Exception>(() => Open(SaveMarker.Create(_rom, 2), running));

        Assert.Equal(1, SaveMarker.Read(_rom, File.ReadAllBytes(SavePath)));
        Assert.Equal([SavePath], Directory.GetFiles(_directory));
    }

    private void CheckAfterOpening(ushort current, ushort previous)
    {
        LocalSession session = Open();
        byte[]? kept = session.LoadPreviousSave();

        Assert.True(session.Resumed);
        Assert.NotNull(kept);
        Assert.Equal(current, SaveMarker.Read(_rom, File.ReadAllBytes(SavePath)));
        Assert.Equal(previous, SaveMarker.Read(_rom, kept));
        Assert.False(File.Exists(SavePath + ".bak.new"));
    }

    private LocalSession Open(byte[]? imported = null, LocalSession? replaced = null)
    {
        DeviceProfileCatalog catalog = DeviceProfileCatalog.Load([("gpl951xx/board.json", """
            {"id":"board","name":"Board","isDefault":true,"buttons":{"A":[{"port":"B","bit":0,"activeLow":true}]}}
            """)]);
        return LocalSession.Open(_directory, "game.bin", new RomImage(_rom), catalog, "board", imported, replaced: replaced);
    }

    private static byte[] Rom()
    {
        var rom = new byte[0x100000];
        Array.Fill(rom, byte.MaxValue);
        "GP-SPIF-HEADER--0123456789abcdef"u8.CopyTo(rom);
        BinaryPrimitives.WriteUInt32LittleEndian(rom.AsSpan(0x7c), 0x9040);
        BinaryPrimitives.WriteUInt16LittleEndian(rom.AsSpan(0x80), 0xee41);
        return rom;
    }
}
