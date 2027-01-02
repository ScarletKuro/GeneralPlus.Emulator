// SPDX-License-Identifier: GPL-2.0-or-later
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using GeneralPlus.Core.Chips;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices.Profiles;
using Xunit;

namespace GeneralPlus.Devices.Tests.Profiles;

public sealed class ProfileImportTests
{
    private static readonly RomImage _rom = new([1, 2, 3]);
    private static readonly string _hash = Convert.ToHexString(SHA1.HashData(_rom.Contents));

    [Fact]
    public void AnImportStandsBesideTheInstalledProfileOfTheSameId()
    {
        DeviceProfileCatalog installed = Installed();
        string json = Board("own", "My own", romSha1: _hash);

        DeviceProfileCatalog catalog = installed.WithImport(json, null, out HandheldControls imported);

        Assert.Equal(2, installed.Profiles.Count);
        Assert.Equal(["fallback", "own", "imported:gpl951xx/own"], catalog.Profiles.Select(profile => profile.Id));
        Assert.True(imported.Imported);
        Assert.Equal(json, catalog.TextOf(imported.Id));
        Assert.Equal("Own board", catalog.Resolve(_rom, "auto").Name);
        Assert.Same(imported, catalog.Resolve(_rom, imported.Id));
        Assert.Equal(["fallback", "own"], catalog.WithoutImport(imported.Id).Profiles.Select(profile => profile.Id));
        Assert.Equal(3, catalog.WithoutImport("own").Profiles.Count);
    }

    [Fact]
    public void AnImportServesARomNoInstalledProfileLists()
    {
        DeviceProfileCatalog catalog = Installed(listed: false).WithImport(Board("mine", "Mine", romSha1: _hash), null, out HandheldControls imported);

        Assert.Same(imported, catalog.Resolve(_rom, "auto"));
    }

    [Fact]
    public void AnImportIsNeverADefaultBoard()
    {
        DeviceProfileCatalog catalog = Installed(listed: false).WithImport(Board("mine", "Mine", isDefault: true), null, out _);

        Assert.Equal("fallback", catalog.ResolveOrDefault(_rom, "auto").Id);
        Assert.Equal("fallback", catalog.Fallback.Id);
    }

    [Fact]
    public void ImportingAnIdAgainUpdatesIt()
    {
        DeviceProfileCatalog catalog = Installed().WithImport(Board("mine", "First"), null, out _)
            .WithImport(Board("MINE", "Second"), null, out HandheldControls second);

        Assert.Same(second, Assert.Single(catalog.Profiles, profile => profile.Imported));
    }

    /// <summary>A game runs on with the board it has while other imports change.</summary>
    [Fact]
    public void OnlyAChangedFileMakesANewProfile()
    {
        DeviceProfileCatalog before = Installed().WithImport(Board("mine", "Mine"), null, out HandheldControls mine);
        DeviceProfileCatalog changed = before.WithImport(Board("other", "Other"), null, out _);

        DeviceProfileCatalog after = before.WithStoredImports(changed.Imports(), out _);
        Assert.Same(mine, after.Resolve(_rom, mine.Id));
        before.WithImport(Board("mine", "Mine"), null, out HandheldControls again);
        Assert.Same(mine, again);
        DeviceProfileCatalog updated = before.WithStoredImports([(DeviceProfileCatalog.ImportName(mine.Id), Board("mine", "Updated"))], out _);
        Assert.Equal("Updated", updated.Resolve(_rom, mine.Id).Name);
        Assert.DoesNotContain(before.WithStoredImports([], out _).Profiles, profile => profile.Imported);
    }

    [Theory]
    [InlineData("alpha", "zulu")]
    [InlineData("zulu", "alpha")]
    public void WhichOfTwoImportsIsAutomaticDoesNotDependOnTheirOrder(string first, string second)
    {
        DeviceProfileCatalog catalog = Installed(listed: false).WithImport(Board(first, first, romSha1: _hash), null, out _)
            .WithImport(Board(second, second, romSha1: _hash), null, out _);

        Assert.Equal("alpha", catalog.Resolve(_rom, "auto").Name);
        Assert.Equal("alpha", catalog.WithImport(Board("alpha", "alpha", romSha1: _hash) + " ", null, out _).Resolve(_rom, "auto").Name);
        Assert.Equal("alpha", Installed(listed: false).WithStoredImports(catalog.Imports().Reverse(), out _).Resolve(_rom, "auto").Name);
    }

    [Theory]
    [InlineData("rom", null, nameof(ChipFamily.Gpl162xx))]
    [InlineData("nand", nameof(ChipFamily.Gpl951xx), nameof(ChipFamily.Gpl162xx))]
    [InlineData(null, nameof(ChipFamily.Gpl162xx), nameof(ChipFamily.Gpl951xx))]
    [InlineData("spi", null, nameof(ChipFamily.Gpl951xx))]
    [InlineData("spi", nameof(ChipFamily.Gpl162xx), nameof(ChipFamily.Gpl162xx))]
    public void TheChipFamilyComesFromTheCartridgeOrElseTheGame(string? cartridge, string? game, string expected)
    {
        Installed().WithImport(Board("mine", "Mine", cartridge: cartridge), game is null ? null : Enum.Parse<ChipFamily>(game),
            out HandheldControls imported);

        Assert.Equal(expected, imported.Family.ToString());
    }

    [Fact]
    public void AMistakeIsRefusedWithItsPlace()
    {
        string json = Board("mine", "Mine").Replace("\"name\"", "\n\"nmae\"");

        InvalidDataException failure = Assert.Throws<InvalidDataException>(() => Installed().WithImport(json, null, out _));

        Assert.StartsWith("Line 2: ", failure.Message, StringComparison.Ordinal);
        Assert.Contains("nmae", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("LineNumber", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void StoredImportsComeBackWithoutABrokenOne()
    {
        DeviceProfileCatalog before = Installed().WithImport(Board("mine", "Mine"), null, out HandheldControls imported);

        DeviceProfileCatalog after = Installed().WithStoredImports([("gpl951xx/broken", "{}"), .. before.Imports()], out string? problem);

        Assert.Equal(before.Profiles.Select(profile => profile.Id), after.Profiles.Select(profile => profile.Id));
        Assert.Equal(before.TextOf(imported.Id), after.TextOf(imported.Id));
        Assert.StartsWith("The imported profile gpl951xx/broken is not used: ", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void ACopyOfEveryInstalledProfileImportsAsTheSameBoard()
    {
        DeviceProfileCatalog catalog = TestProfiles.Catalog;
        foreach (HandheldControls original in catalog.Profiles)
        {
            catalog.WithImport(catalog.TextOf(original.Id), original.Family, out HandheldControls copy);
            Assert.Equal(original.Family, copy.Family);
            Assert.Equal(original.Definition.HardwareIdentity, copy.Definition.HardwareIdentity);
            Assert.True(original.CanSwitchTo(copy), original.Id);
        }
    }

    [Fact]
    public void AFileWithAnyValueMissingOrOfAnotherKindIsRefusedOrValid()
    {
        DeviceProfileCatalog catalog = TestProfiles.Catalog;
        var failures = new SortedSet<string>();
        // Each kind of field once; entries of a list count as one.
        var tried = new HashSet<string>();
        foreach (HandheldControls original in catalog.Profiles)
        {
            JsonNode root = JsonNode.Parse(catalog.TextOf(original.Id))!;
            foreach (string path in Paths(root).Where(path => tried.Add($"{original.Family}{Regex.Replace(path, "[0-9]+", "n")}")).ToArray())
            {
                foreach (string replacement in new[] { "null", "[]", "{}", "[null]", "{\"A\":null}", "-1", "\"\"" })
                {
                    JsonNode changed = root.DeepClone();
                    Replace(changed, path, JsonNode.Parse(replacement));
                    try
                    {
                        catalog.WithImport(changed.ToJsonString(), original.Family, out _);
                    }
                    catch (InvalidDataException)
                    {
                    }
                    catch (Exception exception)
                    {
                        failures.Add($"{original.Id} {path} = {replacement}: {exception.GetType().Name}");
                    }
                }
            }
        }
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    private static IEnumerable<string> Paths(JsonNode? node, string path = "")
    {
        IEnumerable<(string Key, JsonNode? Value)> children = node switch
        {
            JsonObject members => members.Select(member => (member.Key, member.Value)),
            JsonArray items => items.Select((item, index) => (index.ToString(), item)),
            _ => []
        };
        return children.SelectMany(child => Paths(child.Value, $"{path}/{child.Key}").Prepend($"{path}/{child.Key}"));
    }

    private static void Replace(JsonNode node, string path, JsonNode? value)
    {
        string[] keys = path[1..].Split('/');
        foreach (string key in keys[..^1])
        {
            node = node is JsonArray items ? items[int.Parse(key)]! : node[key]!;
        }
        if (node is JsonArray last)
        {
            last[int.Parse(keys[^1])] = value;
        }
        else
        {
            node[keys[^1]] = value;
        }
    }

    private static DeviceProfileCatalog Installed(bool listed = true) => DeviceProfileCatalog.Load(
    [
        ("gpl951xx/fallback.json", Board("fallback", "Fallback", isDefault: true)),
        ("gpl951xx/own.json", Board("own", "Own board", romSha1: listed ? _hash : null)),
    ]);

    private static string Board(string id, string name, string? romSha1 = null, bool isDefault = false, string? cartridge = null)
    {
        string extra = (romSha1 is null ? "" : $"\"romSha1\":[\"{romSha1}\"],") + (isDefault ? "\"isDefault\":true," : "")
            + (cartridge is null ? "" : $"\"cartridge\":\"{cartridge}\",");
        return $$$"""
            {"id":"{{{id}}}","name":"{{{name}}}",{{{extra}}}"buttons":{"A":[{"port":"B","bit":0,"activeLow":true}]}}
            """;
    }
}
