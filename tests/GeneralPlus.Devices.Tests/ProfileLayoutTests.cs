// SPDX-License-Identifier: GPL-2.0-or-later
using System.Reflection;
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
            DeviceProfileCatalog.Default.Profiles.Select(profile => profile.Id));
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
    [InlineData("gpl162xx", "spi")]
    [InlineData("gpl951xx", "tape")]
    public void AFamilyRejectsCartridgesItsMachineCannotBoot(string family, string cartridge)
    {
        string board = $$$"""
            {"id":"board","name":"Board","isDefault":true,"cartridge":"{{{cartridge}}}",
             "buttons":{"A":[{"port":"B","bit":0,"activeLow":true}]}}
            """;
        Assert.Throws<InvalidDataException>(() => DeviceProfileCatalog.Load([(family + "/board.json", board)]));
    }
}
