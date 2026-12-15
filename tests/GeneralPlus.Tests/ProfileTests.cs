// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

internal static class ProfileTests
{
    public static void Run()
    {
        using var directory = new PersistenceTestDirectory();
        string path = Path.Combine(directory.Path, "custom.json");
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
        DeviceProfileCatalog catalog = DeviceProfileCatalog.LoadDirectory(directory.Path);
        HandheldControls controls = catalog.Resolve([], "custom-board");
        var machine = SyntheticMachine.Create();
        controls.Release(machine);
        Expect((machine.Bus.Read(0x7880) & 0x80) == 0, "JSON active-high wiring releases the declared E7 pin.");
        controls.SetButton(machine, 0, true);
        controls.SetButton(machine, 1, true);
        Expect((machine.Bus.Read(0x7880) & 0x80) != 0 && (machine.Bus.Read(0x7870) & 0x1000) == 0
            && machine.PowerKeyPressed, "A custom JSON profile drives new pins and a multi-signal power button.");
        controls.Release(machine);
        Expect(!machine.PowerKeyPressed && (machine.Bus.Read(0x7870) & 0x1000) != 0,
            "Releasing a multi-signal button releases every declared signal.");

        byte[] image = [1, 2, 3];
        string hash = Convert.ToHexString(SHA1.HashData(image));
        string second = definition.Replace("custom-board", "second-board")
            .Replace("\"isDefault\": true", $"\"romSha1\": [\"{hash}\"]");
        File.WriteAllText(Path.Combine(directory.Path, "second.json"), second);
        catalog = DeviceProfileCatalog.LoadDirectory(directory.Path);
        Expect(catalog.Resolve(image, "auto").Id == "second-board" && catalog.Resolve([], "auto").Id == "custom-board",
            "ROM identification and fallback selection are supplied by profile data.");
        File.Delete(Path.Combine(directory.Path, "second.json"));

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
            bool rejected = false;
            try
            {
                DeviceProfileCatalog.LoadDirectory(directory.Path);
            }
            catch (InvalidDataException)
            {
                rejected = true;
            }
            Expect(rejected, "Invalid pins, missing polarity, duplicate properties and invalid catalogs are rejected.");
        }
        string sliding = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "profiles", "sumikko-catch.json"))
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
            bool rejected = false;
            try
            {
                DeviceProfileCatalog.LoadDirectory(directory.Path);
            }
            catch (InvalidDataException)
            {
                rejected = true;
            }
            Expect(rejected, "Sliding encoders reject invalid travel, timing, phases and shared identity pins.");
        }
        File.WriteAllText(path, definition);
        File.WriteAllText(Path.Combine(directory.Path, "duplicate.json"), definition);
        bool duplicateRejected = false;
        try
        {
            DeviceProfileCatalog.LoadDirectory(directory.Path);
        }
        catch (InvalidDataException)
        {
            duplicateRejected = true;
        }
        Expect(duplicateRejected, "Duplicate profile identifiers are rejected.");
        Console.WriteLine("PASS: custom JSON wiring, polarity, multi-signal buttons, fingerprints and validation checks.");
    }

    private static void Expect([DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition)
        {
            throw new Exception(message);
        }
    }
}
