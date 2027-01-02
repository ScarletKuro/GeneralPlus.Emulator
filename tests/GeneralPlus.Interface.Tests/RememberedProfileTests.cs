// SPDX-License-Identifier: GPL-2.0-or-later
using System.Security.Cryptography;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Hosting;
using Xunit;

namespace GeneralPlus.Interface.Tests;

public sealed class RememberedProfileTests
{
    private static readonly byte[] _rom = [1, 2, 3];

    [Theory]
    [InlineData(null)]
    [InlineData("auto")]
    [InlineData("removed")]
    [InlineData("override:removed")]
    public void WithoutAUsableChoiceTheProfileIsAutomatic(string? stored)
    {
        Assert.Equal(new RememberedProfile("auto"), RememberedProfile.Recall(stored, Catalog(recognised: true), new RomImage(_rom)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("auto")]
    [InlineData("removed")]
    public void ThePlayerIsAskedForTheDeviceOfAnUnknownRom(string? stored)
    {
        Assert.Equal(new RememberedProfile(null), RememberedProfile.Recall(stored, Catalog(recognised: false), new RomImage(_rom)));
    }

    [Fact]
    public async Task AStandInGivesWayOnceTheRomIsRecognised()
    {
        string stored = await ChooseAsync("other", Catalog(recognised: false));
        Assert.Equal(new RememberedProfile("other"), RememberedProfile.Recall(stored, Catalog(recognised: false), new RomImage(_rom)));

        RememberedProfile recalled = RememberedProfile.Recall(stored, Catalog(recognised: true), new RomImage(_rom));
        Assert.Equal("auto", recalled.Selection);
        Assert.Equal("auto", recalled.Replacement);
        Assert.Equal("This game now has its own device profile: Own board.", recalled.Notice);
    }

    [Fact]
    public async Task AStandInThatWasRightGivesWaySilently()
    {
        string stored = await ChooseAsync("own", Catalog(recognised: false));
        Assert.Equal(new RememberedProfile("auto", Replacement: "auto"),
            RememberedProfile.Recall(stored, Catalog(recognised: true), new RomImage(_rom)));
    }

    [Fact]
    public async Task AChoiceMadeOverARecognisedProfileStays()
    {
        string stored = await ChooseAsync("other", Catalog(recognised: true));
        Assert.Equal(new RememberedProfile("other"), RememberedProfile.Recall(stored, Catalog(recognised: true), new RomImage(_rom)));
    }

    /// <summary>The player keeps the import they play with, whatever they import later, until an installed profile comes.</summary>
    [Theory]
    [InlineData("imported:gpl951xx/zulu")]
    [InlineData("auto")]
    public async Task AnImportGivesWayOnlyToAnInstalledProfile(string choice)
    {
        string hash = $"\"romSha1\":[\"{Convert.ToHexString(SHA1.HashData(_rom))}\"],";
        DeviceProfileCatalog one = Catalog(recognised: false).WithImport(Board("zulu", "Zulu", hash), null, out _);
        DeviceProfileCatalog both = one.WithImport(Board("alpha", "Alpha", hash), null, out _);
        var rom = new RomImage(_rom);
        string stored = await ChooseAsync(choice, one);

        Assert.Equal(new RememberedProfile("imported:gpl951xx/zulu"), RememberedProfile.Recall(stored, both, rom));
        Assert.Equal(new RememberedProfile("imported:gpl951xx/alpha"),
            RememberedProfile.Recall(await ChooseAsync("imported:gpl951xx/alpha", both), both, rom) with { Selection = "imported:gpl951xx/alpha" });
        // Chosen over the other import, which is automatic.
        Assert.Equal(stored, await ChooseAsync("imported:gpl951xx/zulu", both));
        Assert.Equal(stored, RememberedProfile.Choose("imported:gpl951xx/zulu", both, rom).Replacement);

        RememberedProfile recalled = RememberedProfile.Recall(stored, Catalog(recognised: true).WithStoredImports(both.Imports(), out _), rom);
        Assert.Equal("auto", recalled.Selection);
        Assert.Equal("This game now has its own device profile: Own board.", recalled.Notice);
    }

    [Fact]
    public async Task AnInstalledProfileChosenOverAnImportStays()
    {
        string hash = $"\"romSha1\":[\"{Convert.ToHexString(SHA1.HashData(_rom))}\"],";
        DeviceProfileCatalog catalog = Catalog(recognised: false).WithImport(Board("mine", "Mine", hash), null, out _);

        Assert.Equal(new RememberedProfile("other"), RememberedProfile.Recall(await ChooseAsync("other", catalog), catalog, new RomImage(_rom)));
    }

    private static async Task<string> ChooseAsync(string profile, DeviceProfileCatalog catalog)
    {
        var client = new EmulatorClient(new FakeEmulatorHost());
        await client.OpenAsync("game.bin", new RomImage(_rom), catalog, "fallback");
        await client.SelectProfileAsync(profile);
        return RememberedProfile.Store(client, profile);
    }

    private static DeviceProfileCatalog Catalog(bool recognised)
    {
        string hash = recognised ? $"\"{Convert.ToHexString(SHA1.HashData(_rom))}\"" : "";
        return DeviceProfileCatalog.Load(
        [
            ("gpl951xx/fallback.json", Board("fallback", "Fallback", "\"isDefault\":true,")),
            ("gpl951xx/other.json", Board("other", "Other board", "")),
            ("gpl951xx/own.json", Board("own", "Own board", $"\"romSha1\":[{hash}],")),
        ]);
    }

    private static string Board(string id, string name, string extra) => $$$"""
        {"id":"{{{id}}}","name":"{{{name}}}",{{{extra}}}"buttons":{"A":[{"port":"B","bit":0,"activeLow":true}]}}
        """;
}
