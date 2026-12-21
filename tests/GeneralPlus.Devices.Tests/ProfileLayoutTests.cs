// SPDX-License-Identifier: GPL-2.0-or-later
using System.Reflection;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices.Profiles;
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
        Assert.Contains(catalog.Profiles, profile => profile.Format == CartridgeFormat.Spi);
        Assert.Contains(catalog.Profiles, profile => profile.Format == CartridgeFormat.Nand);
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
}
