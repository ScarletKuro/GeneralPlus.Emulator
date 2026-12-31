// SPDX-License-Identifier: GPL-2.0-or-later
using System.Reflection;
using GeneralPlus.Core.Chips;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Devices.Tests;

public sealed class ProfileLayoutTests
{
    private static readonly string Source = typeof(ProfileLayoutTests).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(attribute => attribute.Key == "ProfileSource").Value ?? "";

    [Fact]
    public void ShippedProfilesLiveInTheFolderOfTheirChipFamily()
    {
        Assert.Empty(Directory.EnumerateFiles(Source, "*.json"));
        DeviceProfileCatalog catalog = DeviceProfileCatalog.LoadDirectory(Source);
        Assert.Contains(catalog.Profiles, profile => profile.Family == ChipFamily.Gpl951xx);
        Assert.Contains(catalog.Profiles, profile => profile.Family == ChipFamily.Gpl162xx);
        Assert.Equal(catalog.Profiles.Select(profile => profile.Id),
            TestProfiles.Catalog.Profiles.Select(profile => profile.Id));
    }

    [Fact]
    public void FamilyComesFromTheDirectoryOnly()
    {
        const string Board = """
            {"id":"board","name":"Board","isDefault":true,
             "buttons":{"A":[{"port":"B","bit":0,"activeLow":true}]}}
            """;
        Assert.Throws<InvalidDataException>(() => DeviceProfileCatalog.Load([("unknown/board.json", Board)]));
        string redundant = Board.Replace("\"id\"", "\"soc\":\"gpl951xx\",\"id\"");
        Assert.Throws<InvalidDataException>(() => DeviceProfileCatalog.Load([("gpl951xx/board.json", redundant)]));
    }

    [Fact]
    public void ACustomDirectoryMayHoldGpl951xxProfilesDirectlyAndOtherFolders()
    {
        const string Board = """
            {"id":"board","name":"Board","isDefault":true,
             "buttons":{"A":[{"port":"B","bit":0,"activeLow":true}]}}
            """;
        DirectoryInfo directory = Directory.CreateTempSubdirectory("gpl951xx-profiles-");
        try
        {
            File.WriteAllText(Path.Combine(directory.FullName, "board.json"), Board);
            File.WriteAllText(Path.Combine(directory.CreateSubdirectory("backup").FullName, "board.json"), Board);
            HandheldControls flat = Assert.Single(DeviceProfileCatalog.LoadDirectory(directory.FullName).Profiles);
            Assert.Equal(ChipFamily.Gpl951xx, flat.Family);

            string family = directory.CreateSubdirectory("gpl951xx").FullName;
            File.WriteAllText(Path.Combine(family, "other.json"), Board.Replace("\"board\"", "\"other\""));
            Assert.Equal("other", Assert.Single(DeviceProfileCatalog.LoadDirectory(directory.FullName).Profiles).Id);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void AnEmptyDirectoryAndAMissingDefaultSayWhatIsWrong()
    {
        using var directory = new PersistenceTestDirectory();
        InvalidDataException empty = Assert.Throws<InvalidDataException>(() => DeviceProfileCatalog.LoadDirectory(directory.Path));
        Assert.Contains("No device profiles", empty.Message);
        const string Board = """{"id":"board","name":"Board","buttons":{"A":[{"port":"B","bit":0,"activeLow":true}]}}""";
        InvalidDataException missing = Assert.Throws<InvalidDataException>(() => DeviceProfileCatalog.Load([("gpl951xx/board.json", Board)]));
        Assert.Contains("Gpl951xx", missing.Message);
    }

    [Theory]
    [InlineData("gpl951xx", "nand")]
    [InlineData("gpl951xx", "rom")]
    [InlineData("gpl951xx", "tape")]
    [InlineData("gpl162xx", "tape")]
    [InlineData("gpl162xx", "3")]
    [InlineData("gpl951xx", "3")]
    public void AFamilyRejectsCartridgesItsMachineCannotBoot(string family, string cartridge)
    {
        string board = $$$"""
            {"id":"board","name":"Board","isDefault":true,"cartridge":"{{{cartridge}}}",
             "buttons":{"A":[{"port":"B","bit":0,"activeLow":true}]}}
            """;
        Assert.Throws<InvalidDataException>(() => DeviceProfileCatalog.Load([(family + "/board.json", board)]));
    }

    /// <summary>Released GPL951xx profiles leave the cartridge out; a GPL162xx board has no usual one.</summary>
    [Theory]
    [InlineData("gpl951xx", true)]
    [InlineData("gpl162xx", false)]
    public void OnlyAGpl951xxProfileMayLeaveOutItsCartridge(string family, bool valid)
    {
        const string Board = """
            {"id":"board","name":"Board","isDefault":true,"buttons":{"A":[{"port":"B","bit":0,"activeLow":true}]}}
            """;
        (string, string)[] profiles = [(family + "/board.json", Board)];

        if (valid)
        {
            Assert.Equal(CartridgeFormat.Spi, DeviceProfileCatalog.Load(profiles).Fallback.Cartridge);
        }
        else
        {
            Assert.Throws<InvalidDataException>(() => DeviceProfileCatalog.Load(profiles));
        }
    }

    /// <summary>B4 selects a GPL162xx board's SPI flash, but is an ordinary pin on a GPL951xx board.</summary>
    [Theory]
    [InlineData("gpl951xx", true)]
    [InlineData("gpl162xx", false)]
    public void TheFlashSelectPinIsTakenOnlyOnAGpl162xxBoard(string family, bool free)
    {
        const string Board = """
            {"id":"board","name":"Board","isDefault":true,"cartridge":"spi","buttons":{"A":[{"port":"B","bit":4,"activeLow":true}]}}
            """;

        Exception? problem = Record.Exception(() => DeviceProfileCatalog.Load([(family + "/board.json", Board)]));

        Assert.Equal(free, problem is null);
    }
}
