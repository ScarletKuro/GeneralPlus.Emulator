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
        Assert.Equal("game (BIOS).sav", NameFor("game.bin", _rom, Bios(1)));
        Save("game.bin", _rom, Bios(1));
        Assert.Equal("game (BIOS).sav", NameFor("renamed.bin", _rom, Bios(1)));
        Assert.Equal("game.sav", NameFor("renamed.bin", _rom));
    }

    // The name decides nothing here either: the save says which BIOS it was started from.
    [Fact]
    public void ARenamedBiosSaveStaysWithItsBios()
    {
        Save("game.bin", _rom, Bios(1));
        File.Move(Path.Combine(_directory, "game (BIOS).sav"), Path.Combine(_directory, "friend.sav"));
        Assert.Equal("friend.sav", NameFor("game.bin", _rom, Bios(1)));
        Assert.Equal("game.sav", NameFor("game.bin", _rom));
        Save("game.bin", _rom);
        File.Move(Path.Combine(_directory, "game.sav"), Path.Combine(_directory, "other (BIOS).sav"));
        Assert.Equal("other (BIOS).sav", NameFor("game.bin", _rom));
    }

    [Fact]
    public void EveryBiosHasASaveOfItsOwn()
    {
        Save("game.bin", _rom, Bios(1));
        Assert.Equal("game (BIOS) (2).sav", NameFor("game.bin", _rom, Bios(2)));
        Save("game.bin", _rom, Bios(2));
        Assert.Equal("game (BIOS).sav", NameFor("game.bin", _rom, Bios(1)));
        Assert.True(Open("game.bin", _rom, Bios(1)).Resumed);
        Assert.True(Open("game.bin", _rom, Bios(2)).Resumed);
    }

    // Release 3.4.0 does not write the BIOS into the header; the running state holds it.
    [Theory]
    [InlineData(true)]
    // An image without the SPI header, which only a BIOS can start.
    [InlineData(false)]
    public void AReleasedBiosSaveStaysWithItsBios(bool header)
    {
        if (!header)
        {
            _rom.AsSpan(0, 16).Fill(byte.MaxValue);
        }
        Save("game.bin", _rom, Bios(1));
        string path = Path.Combine(_directory, "game.rom.0123456789ab.sav");
        File.WriteAllBytes(path, Released(File.ReadAllBytes(Path.Combine(_directory, "game (BIOS).sav"))));
        File.Delete(Path.Combine(_directory, "game (BIOS).sav"));

        Assert.Equal("game.sav", NameFor("game.bin", _rom));
        Assert.Equal("game (BIOS).sav", NameFor("game.bin", _rom, Bios(2)));
        Assert.Equal(Path.GetFileName(path), NameFor("game.bin", _rom, Bios(1)));
        Assert.True(Open("game.bin", _rom, Bios(1)).Resumed);
    }

    // The version 2 container: a 72-byte header, then the same payload.
    private static byte[] Released(byte[] container)
    {
        byte[] file = [.. container[..72], .. container[80..^32]];
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(8), 2);
        return [.. file, .. SHA256.HashData(file)];
    }

    // An import takes over the game's save for the way it is started now.
    [Fact]
    public void AnImportFromAnotherBiosIsFoundAgain()
    {
        byte[] imported = Save("game.bin", _rom, Bios(1));
        LocalSession.Open(_directory, "game.bin", new RomImage(_rom), Catalog(), "board", imported);
        Assert.Equal("game.sav", NameFor("game.bin", _rom));
        Assert.True(Open("game.bin", _rom).Session.SpiSession.HasSave);
        Assert.Equal(2, Directory.GetFiles(_directory).Length);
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
        Assert.Null(SaveOwner.StoredBootIdentity(path, new RomImage(_rom)));
        Assert.False(SaveOwner.Matches(path, SHA256.HashData(_rom)));
    }

    private string NameFor(string name, byte[] rom, byte[]? bootRom = null)
    {
        return Path.GetFileName(SaveFolder.PathFor(_directory, name, new RomImage(rom), bootRom));
    }

    private LocalSession Open(string name, byte[] rom, byte[]? bootRom = null)
    {
        return LocalSession.Open(_directory, name, new RomImage(rom), Catalog(), "board", bootRom: bootRom);
    }

    private static DeviceProfileCatalog Catalog()
    {
        return DeviceProfileCatalog.Load([("gpl951xx/board.json", """
            {"id":"board","name":"Board","isDefault":true,"buttons":{"A":[{"port":"B","bit":0,"activeLow":true}]}}
            """)]);
    }

    private byte[] Save(string name, byte[] rom, byte[]? bootRom = null)
    {
        LocalSession session = Open(name, rom, bootRom);
        Assert.IsType<Gpl951xx>(session.Machine).RunFrame();
        return session.Save();
    }

    // A boot image that loops in place; the first byte tells them apart.
    private static byte[] Bios(byte first)
    {
        var bios = new byte[MemoryBus.BootRomSize];
        for (int offset = 2; offset < bios.Length - 32; offset += 2)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bios.AsSpan(offset), 0xee41);
        }
        for (int vector = bios.Length - 32; vector < bios.Length; vector += 2)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bios.AsSpan(vector), 0x8010);
        }
        bios[0] = first;
        return bios;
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
