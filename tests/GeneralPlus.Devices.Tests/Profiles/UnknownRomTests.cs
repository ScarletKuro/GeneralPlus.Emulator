// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices.Profiles;
using Xunit;

namespace GeneralPlus.Devices.Tests.Profiles;

/// <summary>What a ROM no profile lists shows about its device.</summary>
public sealed class UnknownRomTests
{
    private static readonly DeviceProfileCatalog _catalog = DeviceProfileCatalog.Load([
        ("gpl951xx/spi.json", Board("old-spi", "spi")),
        ("gpl162xx/nand.json", Board("nand", "nand")),
        ("gpl162xx/rom.json", Board("rom", "rom")),
        ("gpl162xx/spi.json", Board("new-spi", "spi"))]);

    [Theory]
    [InlineData("GP-SPIF-HEADER--0123456789abcdef", false, "old-spi")]
    [InlineData("PGpssiipps", false, "new-spi")]
    [InlineData("PGandnandn", false, "nand")]
    [InlineData("vectors", false, "rom")]
    [InlineData("vectors", true, "rom old-spi")]
    [InlineData("nothing", true, "old-spi")]
    [InlineData("nothing", false, "")]
    public void OnlyProfilesItCouldStartWithAreOffered(string kind, bool hasBootRom, string expected)
    {
        RomImage rom = Rom(kind);

        Assert.Equal(expected, string.Join(' ', _catalog.Candidates(RomIdentity.Of(rom), hasBootRom).Select(profile => profile.Id)));
        Assert.Throws<InvalidDataException>(() => _catalog.Resolve(rom, "auto"));
    }

    private static RomImage Rom(string kind)
    {
        var rom = new byte[0x100000];
        Array.Fill(rom, byte.MaxValue);
        if (kind == "vectors")
        {
            BinaryPrimitives.WriteUInt16LittleEndian(rom.AsSpan(2 * 0xfff7), 0x9000);
        }
        else if (kind != "nothing")
        {
            System.Text.Encoding.ASCII.GetBytes(kind).CopyTo(rom, 0);
        }
        return new RomImage(rom);
    }

    private static string Board(string id, string cartridge) => $$$"""
        {"id":"{{{id}}}","name":"{{{id}}}","isDefault":true,"cartridge":"{{{cartridge}}}",
         "buttons":{"A":[{"port":"A","bit":1,"activeLow":true}]}}
        """;
}
