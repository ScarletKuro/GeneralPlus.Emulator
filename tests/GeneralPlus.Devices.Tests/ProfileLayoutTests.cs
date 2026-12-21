// SPDX-License-Identifier: GPL-2.0-or-later
using System.Reflection;
using System.Text.Json;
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
        string[] families = Directory.EnumerateDirectories(Source).Select(Path.GetFileName).OfType<string>().ToArray();
        Assert.NotEmpty(families);
        Assert.All(families, family => Assert.Contains(family, SystemOnChip.Supported));

        string[] files = families
            .SelectMany(family => Directory.EnumerateFiles(Path.Combine(Source, family), "*.json"))
            .ToArray();
        // Builds copy every family's profiles into one flat folder.
        Assert.Equal(files.Length, files.Select(Path.GetFileName).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        DeviceProfileCatalog catalog = DeviceProfileCatalog.Load(
            files.Select(path => (Path.GetFileName(path), File.ReadAllText(path))));

        foreach (string path in files)
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
            string id = document.RootElement.GetProperty("id").GetString() ?? "";
            HandheldControls profile = catalog.Profiles.Single(candidate => candidate.Id == id);
            Assert.Equal(Path.GetFileName(Path.GetDirectoryName(path)), profile.Definition.Soc);
        }
    }

    [Fact]
    public void ProfilesDefaultToGpl951xxAndRejectUnknownFamilies()
    {
        const string Definition = """
            {{ {0}"id": "board", "name": "Board", "isDefault": true,
              "buttons": {{ "A": [{{ "type": "gpio", "port": "B", "bit": 0, "activeLow": true }}] }} }}
            """;
        DeviceProfileCatalog implicitFamily = DeviceProfileCatalog.Load([("board.json", string.Format(Definition, ""))]);
        Assert.Equal(SystemOnChip.Gpl951xx, implicitFamily.Fallback.Definition.Soc);

        var exception = Assert.Throws<InvalidDataException>(() =>
            DeviceProfileCatalog.Load([("board.json", string.Format(Definition, "\"soc\": \"unknown-soc\", "))]));
        Assert.Contains("unknown-soc", exception.Message);
    }
}
