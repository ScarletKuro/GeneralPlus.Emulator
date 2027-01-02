// SPDX-License-Identifier: GPL-2.0-or-later
using System.Security.Cryptography;
using Bunit;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Hosting;
using GeneralPlus.Interface.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GeneralPlus.Interface.Tests;

/// <summary>Importing, removing and copying device profiles, in the client and on the page.</summary>
public sealed class ProfileImportTests : BunitContext
{
    private static readonly byte[] _rom = [.. "GP-SPIF-HEADER--0123456789abcdef"u8, .. new byte[0x100000 - 32]];
    private static readonly string _hash = Convert.ToHexString(SHA1.HashData(_rom));
    private static readonly string _setting = "profile:" + Convert.ToHexString(SHA256.HashData(_rom));

    private readonly FakeEmulatorHost _host = new()
    {
        Catalog = DeviceProfileCatalog.Load([("gpl951xx/fallback.json", Board("fallback", "Fallback", "\"isDefault\":true,")),
            ("gpl951xx/other.json", Board("other", "Other board"))]),
    };
    private readonly BunitJSModuleInterop _script;

    public ProfileImportTests()
    {
        Services.AddSingleton<IEmulatorHost>(_host);
        Services.AddSingleton(new EmulatorClient(_host));
        JSInterop.Mode = JSRuntimeMode.Loose;
        _script = JSInterop.SetupModule("./_content/GeneralPlus.Interface/js/interface.js");
        _script.Mode = JSRuntimeMode.Loose;
        _script.Setup<string?>("loadSetting", _setting).SetResult("fallback");
    }

    [Fact]
    public async Task TheRunningGameKeepsItsBoardWhenTheAutomaticOneChanges()
    {
        EmulatorClient client = await OpenClientAsync();

        ProfileImport import = await client.ImportProfileAsync(Board("mine", "Mine", $"\"romSha1\":[\"{_hash}\"],"), null);

        Assert.Equal("fallback", client.Controls?.Id);
        Assert.Equal("fallback", client.ProfileSelection);
        Assert.Equal(import.Imported, client.AutomaticControls);
        Assert.Equal(["Mine", "Fallback", "Other board"], new ProfileList(client.ProfileChoices).Offered.Select(choice => choice.Controls.Name));
        Assert.True(client.CanApply("auto"));
        await client.SelectProfileAsync("auto");
        Assert.Equal("Automatic · Mine", client.ProfileSummary);
        await Assert.ThrowsAsync<EmulatorHostException>(() => client.RemoveProfileAsync(import.Imported.Id));
    }

    [Fact]
    public async Task AnUpdatedImportCanBeAppliedAgain()
    {
        EmulatorClient client = await OpenClientAsync();
        string id = (await client.ImportProfileAsync(Board("mine", "First"), null)).Imported.Id;
        await client.SelectProfileAsync(id);
        Assert.False(client.CanApply(id));

        await client.ImportProfileAsync(Board("mine", "Second"), null);

        Assert.True(client.CanApply(id));
        Assert.True(client.RestartsDevice(id));
        await client.SelectProfileAsync(id);
        Assert.Equal("Second", client.ProfileName);
    }

    [Fact]
    public void AnInstalledProfileTakesOverFromAnImportWithANotice()
    {
        var rom = new RomImage(_rom);
        string listing = $"\"romSha1\":[\"{_hash}\"],";
        DeviceProfileCatalog imported = _host.Catalog.WithImport(Board("mine", "Mine", listing), null, out HandheldControls mine);

        RememberedProfile first = RememberedProfile.Recall(null, imported, rom);
        Assert.Equal(new RememberedProfile("auto", Replacement: mine.Id), first);
        Assert.Equal(new RememberedProfile("auto"), RememberedProfile.Recall(mine.Id, imported, rom));

        DeviceProfileCatalog updated = DeviceProfileCatalog.Load([("gpl951xx/new.json", Board("new", "New board", "\"isDefault\":true," + listing))])
            .WithStoredImports(imported.Imports(), out _);
        Assert.Equal(new RememberedProfile("auto", "This game now has its own device profile: New board.", "auto"),
            RememberedProfile.Recall(mine.Id, updated, rom));

        // Chosen over the installed one, it stays.
        string? chosen = RememberedProfile.Choose(mine.Id, updated, rom).Replacement;
        Assert.Equal(new RememberedProfile(mine.Id), RememberedProfile.Recall(chosen, updated, rom));
    }

    [Fact]
    public void ARomThatDoesNotOpenIsTriedAgainWithTheImport()
    {
        _host.OpenFailure = "Not a game image";
        IRenderedComponent<EmulatorApp> app = Started();
        Assert.Empty(app.FindAll(".import-profile"));
        Open(app);
        app.WaitForAssertion(() => Assert.Single(app.FindAll(".import-profile")));

        Import(app, "Import a device profile for this ROM", "{}");
        app.WaitForAssertion(() => Assert.Contains("mine.json was not imported", app.Find(".status-message").TextContent));
        Assert.Single(app.FindAll(".import-profile"));
        // The fullscreen layout shows errors only.
        Assert.Single(app.FindAll(".status-message.error"));

        _host.OpenFailure = null;
        Import(app, "Import a device profile for this ROM", Board("mine", "Mine"));
        app.WaitForAssertion(() => Assert.Contains("Mine", app.Find(".profile-trigger").TextContent));
        Assert.Empty(app.FindAll(".import-profile"));
        Assert.Contains(_script.Invocations["storeSetting"],
            invocation => invocation.Arguments.SequenceEqual([_setting, "imported:gpl951xx/mine"]));
    }

    [Fact]
    public void AFailedOpenIsAnErrorThatCanBeClosed()
    {
        _host.OpenFailure = "Not a game image";
        IRenderedComponent<EmulatorApp> app = Started();
        Open(app);
        app.WaitForAssertion(() => Assert.Contains("Not a game image", app.Find(".status-message.error").TextContent));

        app.Find(".dismiss-message").Click();

        Assert.Empty(app.FindAll(".status-message.error, .import-profile, .dismiss-message"));
    }

    [Fact]
    public void ThePickerImportsCopiesAndRemoves()
    {
        _script.Setup<string>("showDialog", "profile-dialog", ".profile-trigger", "fallback");
        IRenderedComponent<EmulatorApp> app = Started();
        Open(app);
        app.WaitForAssertion(() => app.Find(".profile-trigger"));
        app.Find(".profile-trigger").Click();

        Import(app, "Import a device profile", "{");
        app.WaitForAssertion(() => Assert.Contains("mine.json was not imported", app.Find(".profile-error").TextContent));

        Import(app, "Import a device profile", Board("mine", "Mine"));
        app.WaitForAssertion(() => Assert.Contains("Imported", app.Find(".profile-row").TextContent));
        Assert.Empty(app.FindAll(".profile-error"));
        Assert.True(app.Find(".profile-row input").HasAttribute("checked"));
        Assert.False(app.Find("#profile-dialog .primary").HasAttribute("disabled"));
        Assert.Empty(_host.SelectedProfiles);

        app.Find("button[aria-label='Save a copy of the chosen profile']").Click();
        Assert.Equal(("mine.json", Board("mine", "Mine")), _host.ExportedProfile);

        app.Find(".profile-remove").Click();
        Assert.Equal(3, app.FindAll(".profile-row").Count);
        app.Find(".profile-remove").Click();
        app.WaitForAssertion(() => Assert.Equal(2, app.FindAll(".profile-row").Count));
        Assert.Empty(app.FindAll(".profile-remove"));
        Assert.True(app.Find(".profile-list input").HasAttribute("checked"));
    }

    [Fact]
    public void ABoardWithOtherCircuitsWaitsForTheRomToBeOpenedAgain()
    {
        _host.Catalog = DeviceProfileCatalog.Load([("gpl162xx/fallback.json", Board("fallback", "Fallback", "\"isDefault\":true,\"cartridge\":\"nand\","))]);
        byte[] rom = [.. "PGandnandn"u8];
        string setting = "profile:" + Convert.ToHexString(SHA256.HashData(rom));
        _script.Setup<string?>("loadSetting", setting).SetResult("fallback");
        _script.Setup<string>("showDialog", "profile-dialog", ".profile-trigger", "fallback");
        IRenderedComponent<EmulatorApp> app = Started();
        Open(app, rom);
        app.WaitForAssertion(() => app.Find(".profile-trigger"));
        app.Find(".profile-trigger").Click();

        Import(app, "Import a device profile", Board("mine", "Mine",
            "\"cartridge\":\"nand\",\"eeprom\":{\"port\":\"A\",\"clock\":0,\"data\":1,\"size\":256},"));
        app.WaitForAssertion(() => Assert.Contains("opened again", app.Find(".profile-row").TextContent));
        app.Find("#profile-dialog .primary").Click();

        app.WaitForAssertion(() => Assert.Contains("Open the ROM again", app.Find(".status-message").TextContent));
        Assert.Empty(_host.SelectedProfiles);
        Assert.Contains(_script.Invocations["storeSetting"],
            invocation => invocation.Arguments.SequenceEqual([setting, "imported:gpl162xx/mine"]));
    }

    private IRenderedComponent<EmulatorApp> Started()
    {
        _script.Setup<bool>("start", _ => true).SetResult(true);
        IRenderedComponent<EmulatorApp> app = Render<EmulatorApp>();
        app.WaitForAssertion(() => Assert.Contains("Ready when you are", app.Find(".status-message").TextContent));
        return app;
    }

    private static void Open(IRenderedComponent<EmulatorApp> app, byte[]? rom = null)
    {
        app.FindComponents<InputFile>()[0].UploadFiles(InputFileContent.CreateFromBinary(rom ?? _rom, "game.bin"));
    }

    private static void Import(IRenderedComponent<EmulatorApp> app, string label, string json)
    {
        app.FindComponents<FileButton>().Single(button => button.Instance.Label == label).FindComponent<InputFile>()
            .UploadFiles(InputFileContent.CreateFromText(json, "mine.json"));
    }

    private async Task<EmulatorClient> OpenClientAsync()
    {
        var client = new EmulatorClient(_host);
        await client.OpenAsync("game.bin", new RomImage(_rom), _host.Catalog, "fallback");
        return client;
    }

    private static string Board(string id, string name, string extra = "") => $$$"""
        {"id":"{{{id}}}","name":"{{{name}}}",{{{extra}}}"buttons":{"A":[{"port":"B","bit":0,"activeLow":true}]}}
        """;
}
