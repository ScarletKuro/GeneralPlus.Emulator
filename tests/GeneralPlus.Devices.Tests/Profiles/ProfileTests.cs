// SPDX-License-Identifier: GPL-2.0-or-later
using System.Security.Cryptography;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Devices.Tests.Profiles;

public sealed class ProfileTests
{
    [Fact]
    public void CustomProfilesWireButtonsAndResolveFingerprints()
    {
        using var directory = new PersistenceTestDirectory();
        string family = Directory.CreateDirectory(Path.Combine(directory.Path, "gpl951xx")).FullName;
        try
        {
            CheckProfiles(directory.Path, family);
        }
        finally
        {
            foreach (string file in Directory.EnumerateFiles(family))
            {
                File.Delete(file);
            }
            Directory.Delete(family);
        }
    }

    private static void CheckProfiles(string root, string family)
    {
        string path = Path.Combine(family, "custom.json");
        const string definition = """
            {
              "id": "custom-board",
              "name": "Custom board",
              "isDefault": true,
              "buttons": {
                "A": [{ "type": "gpio", "port": "E", "bit": 7, "activeLow": false }],
                "B": [{ "type": "powerKey" }, { "type": "gpio", "port": "C", "bit": 12, "activeLow": true }]
              }
            }
            """;
        File.WriteAllText(path, definition);
        DeviceProfileCatalog catalog = DeviceProfileCatalog.LoadDirectory(root);
        HandheldControls controls = catalog.Resolve(new RomImage([]), "custom-board");
        var machine = SyntheticMachine.Create(timerInterrupt: true);
        controls.Release(machine);
        Assert.True((machine.Bus.Read(0x7880) & 0x80) == 0, "JSON active-high wiring releases the declared E7 pin.");
        controls.SetButton(machine, 0, true);
        controls.SetButton(machine, 1, true);
        Assert.True((machine.Bus.Read(0x7880) & 0x80) != 0 && (machine.Bus.Read(0x7870) & 0x1000) == 0
            && machine.PowerKeyPressed, "A custom JSON profile drives new pins and a multi-signal power button.");
        controls.Release(machine);
        Assert.True(!machine.PowerKeyPressed && (machine.Bus.Read(0x7870) & 0x1000) != 0,
            "Releasing a multi-signal button releases every declared signal.");

        byte[] image = [1, 2, 3];
        string hash = Convert.ToHexString(SHA1.HashData(image));
        string second = definition.Replace("custom-board", "second-board")
            .Replace("\"isDefault\": true", $"\"romSha1\": [\"{hash}\"]");
        File.WriteAllText(Path.Combine(family, "second.json"), second);
        catalog = DeviceProfileCatalog.LoadDirectory(root);
        Assert.True(catalog.ResolveOrDefault(new RomImage(image), "auto").Id == "second-board" && catalog.ResolveOrDefault(new RomImage([]), "auto").Id == "custom-board",
            "ROM identification and fallback selection are supplied by profile data.");
        File.Delete(Path.Combine(family, "second.json"));

        foreach (string invalid in new[]
        {
            definition.Replace("\"bit\": 7", "\"bit\": 16"),
            definition.Replace("\"port\": \"E\"", "\"port\": \"G\""),
            definition.Replace(", \"activeLow\": false", ""),
            definition.Replace("\"bit\": 7", "\"bit\": 7, \"bit\": 8"),
            definition.Replace("\"isDefault\": true", "\"isDefault\": false"),
            definition.Replace("\"isDefault\": true", "\"isDefault\": true, \"symbols\": {\"Missing\": \"○\"}"),
            definition.Replace("\"isDefault\": true", "\"isDefault\": true, \"symbols\": {\"A\": \" \"}"),
            definition.Replace("\"name\": \"Custom board\"", "\"unknown\": true"),
            definition.Replace("\"name\": \"Custom board\"", "\"name\": \"Custom board\", \"display\": { \"width\": 0 }"),
            definition.Replace("\"name\": \"Custom board\"", "\"name\": \"Custom board\", \"portDefaults\": { \"G\": 0 }"),
            definition.Replace("\"name\": \"Custom board\"", "\"name\": \"Custom board\", \"directions\": { \"left\": [] }")
        })
        {
            File.WriteAllText(path, invalid);
            Assert.Throws<InvalidDataException>(() => DeviceProfileCatalog.LoadDirectory(root));
        }
        string sliding = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "profiles", "gpl951xx", "sumikko-catch.json"))
            .Replace("\"id\": \"sumikko-catch\"", "\"id\": \"custom-board\", \"isDefault\": true");
        foreach (string invalid in new[]
        {
            sliding.Replace("\"maximumPosition\": 20", "\"maximumPosition\": 0"),
            sliding.Replace("\"maximumPosition\": 20,", ""),
            sliding.Replace("\"entryFrames\": 3", "\"entryFrames\": 31"),
            sliding.Replace("[0, 2, 3, 1]", "[0, 3, 2, 1]"),
            sliding.Replace("\"bit\": 0", "\"bit\": 3")
        })
        {
            File.WriteAllText(path, invalid);
            Assert.Throws<InvalidDataException>(() => DeviceProfileCatalog.LoadDirectory(root));
        }
        File.WriteAllText(path, definition);
        File.WriteAllText(Path.Combine(family, "duplicate.json"), definition);
        Assert.Throws<InvalidDataException>(() => DeviceProfileCatalog.LoadDirectory(root));
    }

    [Theory]
    [InlineData("gpl162xx", """{"infrared":{"led":{"port":"C","bit":6},"receiver":{"port":"C","bit":7}}}""", true)]
    [InlineData("gpl162xx", """{"infrared":{"led":{"port":"C","bit":6},"receiver":{"port":"C","bit":6}}}""", false)]
    [InlineData("gpl162xx", """{"timer":"B"}""", false)]
    [InlineData("gpl951xx", """{"infrared":{"led":{"port":"C","bit":6},"receiver":{"port":"C","bit":7}}}""", false)]
    [InlineData("gpl951xx", """{"timer":"B"}""", true)]
    public void EachChipFamilyHasItsOwnKindOfLink(string family, string link, bool valid)
    {
        string cartridge = family == "gpl162xx" ? "nand" : "spi";
        string board = $$"""
            {"id":"board","name":"Board","isDefault":true,"cartridge":"{{cartridge}}",
             "buttons":{"A":[{"port":"A","bit":1,"activeLow":true}]},"link":{{link}}}
            """;
        Exception? problem = Record.Exception(() => DeviceProfileCatalog.Load([($"{family}/board.json", board)]));
        if (valid)
        {
            Assert.Null(problem);
        }
        else
        {
            Assert.IsType<InvalidDataException>(problem);
            Assert.Contains("link", problem.Message);
        }
    }
}
