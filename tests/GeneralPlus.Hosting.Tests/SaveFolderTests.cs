// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Security.Cryptography;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices.Profiles;
using Xunit;

namespace GeneralPlus.Hosting.Tests;

/// <summary>Saves are named for people and found by what they hold.</summary>
public sealed class SaveFolderTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("save-folder-").FullName;
    private readonly byte[] _rom = Rom(0);

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [Theory]
    [InlineData("My game 1.4.bin", "My game 1.4.sav")]
    [InlineData("", "game.sav")]
    [InlineData("...bin", "game.sav")]
    [InlineData("a/b.bin", "b.sav")]
    public void ASaveIsNamedAfterTheRom(string rom, string save)
    {
        Assert.Equal(save, NameFor(rom, _rom));
    }

    [Fact]
    public void ARenamedRomOrSaveStaysTogether()
    {
        Save("first.bin", _rom);
        Assert.Equal("first.sav", NameFor("second.bin", _rom));
        File.Move(Path.Combine(_directory, "first.sav"), Path.Combine(_directory, "from a friend.sav"));
        Assert.Equal("from a friend.sav", NameFor("first.bin", _rom));
        LocalSession session = Open("first.bin", _rom);
        Assert.True(session.Resumed);
        session.Save();
        Assert.Single(Directory.GetFiles(_directory));
    }

    // The Android app of release 3.4.0 named saves by the ROM's SHA-256.
    [Fact]
    public void ASaveNamedByItsHashIsStillFound()
    {
        Save("game.bin", _rom);
        string hashed = Convert.ToHexString(SHA256.HashData(_rom)) + ".sav";
        File.Move(Path.Combine(_directory, "game.sav"), Path.Combine(_directory, hashed));
        Assert.Equal(hashed, NameFor("game.bin", _rom));
    }

    [Fact]
    public void DifferentGamesWithOneNameHaveSavesOfTheirOwn()
    {
        byte[] other = Rom(1);
        Save("game.bin", _rom);
        Assert.Equal("game (2).sav", NameFor("game.bin", other));
        Save("game.bin", other);
        Assert.Equal("game.sav", NameFor("game.bin", _rom));
        Assert.Equal("game (2).sav", NameFor("game.bin", other));
        Assert.Equal("game (3).sav", NameFor("game.bin", Rom(2)));
    }

    [Fact]
    public void TheRomsOwnNameWinsOverACopy()
    {
        Save("game.bin", _rom);
        string copy = Path.Combine(_directory, "game - before the exam.sav");
        File.Copy(Path.Combine(_directory, "game.sav"), copy);
        File.SetLastWriteTimeUtc(copy, DateTime.UtcNow.AddHours(1));
        Assert.Equal("game.sav", NameFor("game.bin", _rom));
    }

    [Fact]
    public void StartingFromTheBiosHasASaveOfItsOwn()
    {
        Save("game.bin", _rom);
        Assert.Equal("game (BIOS).sav", NameFor("game.bin", _rom, fromBootRom: true));
        File.Move(Path.Combine(_directory, "game.sav"), Path.Combine(_directory, "game (BIOS).sav"));
        Assert.Equal("game (BIOS).sav", NameFor("renamed.bin", _rom, fromBootRom: true));
        Assert.Equal("game.sav", NameFor("game.bin", _rom));
    }

    [Fact]
    public void OtherFilesAreLeftAlone()
    {
        File.WriteAllText(Path.Combine(_directory, "game.sav"), "not a save");
        File.WriteAllBytes(Path.Combine(_directory, "large.sav"), new byte[1000]);
        Assert.Equal("game (2).sav", NameFor("game.bin", _rom));
    }

    [Fact]
    public void SavesOfBothChipsNameTheirGame()
    {
        var hash = new byte[SHA256.HashSizeInBytes];
        hash.AsSpan().Fill(7);
        var save = new byte[200];
        "GPLNAND\0"u8.CopyTo(save);
        hash.CopyTo(save, 16);
        string path = Path.Combine(_directory, "nand.sav");
        File.WriteAllBytes(path, save);
        Assert.True(SaveOwner.Matches(path, hash));
        Assert.False(SaveOwner.Matches(path, SHA256.HashData(_rom)));
    }

    private string NameFor(string name, byte[] rom, bool fromBootRom = false)
    {
        return Path.GetFileName(SaveFolder.PathFor(_directory, name, rom, fromBootRom));
    }

    private LocalSession Open(string name, byte[] rom)
    {
        DeviceProfileCatalog catalog = DeviceProfileCatalog.Load([("gpl951xx/board.json", """
            {"id":"board","name":"Board","isDefault":true,"buttons":{"A":[{"port":"B","bit":0,"activeLow":true}]}}
            """)]);
        return LocalSession.Open(_directory, name, rom, catalog, "auto");
    }

    private void Save(string name, byte[] rom)
    {
        LocalSession session = Open(name, rom);
        Assert.IsType<Gpl951xx>(session.Machine).RunFrame();
        session.Save();
    }

    // A program that loops in place; the last byte tells the images apart.
    private static byte[] Rom(byte last)
    {
        var rom = new byte[0x100000];
        Array.Fill(rom, byte.MaxValue);
        "GP-SPIF-HEADER--0123456789abcdef"u8.CopyTo(rom);
        BinaryPrimitives.WriteUInt32LittleEndian(rom.AsSpan(0x7c), 0x9040);
        BinaryPrimitives.WriteUInt16LittleEndian(rom.AsSpan(0x80), 0xee41);
        rom[^1] = last;
        return rom;
    }
}
