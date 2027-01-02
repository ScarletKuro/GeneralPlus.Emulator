// SPDX-License-Identifier: GPL-2.0-or-later
using System.Security.Cryptography;
using Bunit;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Hosting;
using GeneralPlus.Interface.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GeneralPlus.Interface.Tests;

/// <summary>Opening a ROM that no device profile lists: the player says which device it is from, and nothing runs before.</summary>
public sealed class UnknownRomTests : BunitContext
{
    private static readonly byte[] _rom = [.. "GP-SPIF-HEADER--0123456789abcdef"u8, .. new byte[0x100000 - 32]];
    private static readonly string _setting = Setting(_rom);

    private readonly FakeEmulatorHost _host = new()
    {
        Catalog = DeviceProfileCatalog.Load([.. Enumerable.Range(1, 9).Select(number => ($"gpl951xx/{number}.json", Board($"board-{number}", $"Board {number}"))),
            ("gpl162xx/other.json", Board("other", "Other chip", "nand"))]),
    };
    private readonly BunitJSModuleInterop _script;
    private readonly JSRuntimeInvocationHandler<string> _dialog;

    public UnknownRomTests()
    {
        Services.AddSingleton<IEmulatorHost>(_host);
        Services.AddSingleton<EmulatorClient>();
        JSInterop.Mode = JSRuntimeMode.Loose;
        _script = JSInterop.SetupModule("./_content/GeneralPlus.Interface/js/interface.js");
        _script.Mode = JSRuntimeMode.Loose;
        _dialog = _script.Setup<string>("showDialog", "profile-dialog", ".options-menu:not(.card-menu) > summary", "");
    }

    [Fact]
    public void TheChosenDeviceOpensTheRomAndIsRemembered()
    {
        IRenderedComponent<EmulatorApp> app = Asked(_rom);

        Assert.Equal(ProfileMessages.UnknownRom, app.Find("#profile-title").TextContent);
        Assert.Contains("game.bin", app.Find("#profile-description").TextContent);
        Assert.Equal(9, app.FindAll(".profile-list input").Count);
        Assert.Empty(app.FindAll(".profile-list input[checked], .profile-list input[value='auto']"));
        Assert.DoesNotContain("Other chip", app.Find(".profile-list").TextContent);
        Assert.True(app.Find("#profile-dialog .primary").HasAttribute("disabled"));
        Assert.Null(_host.OpenedRom);
        Assert.Equal(BuildInfo.DeviceRequestUrl, app.Find(".profile-missing a").GetAttribute("href"));

        app.Find("input[value='board-7']").Change(true);
        Assert.Null(_host.OpenedRom);
        app.Find("#profile-dialog .primary").Click();
        _dialog.SetResult("apply");

        app.WaitForAssertion(() => Assert.Equal("board-7", _host.OpenedProfile));
        Assert.Equal(_rom, _host.OpenedRom);
        Assert.Contains(_script.Invocations["storeSetting"], call => call.Arguments.SequenceEqual([_setting, "board-7"]));
    }

    [Fact]
    public void GoingBackKeepsTheRunningGame()
    {
        byte[] first = [1, 2, 3];
        _script.Setup<string?>("loadSetting", Setting(first)).SetResult("board-2");
        IRenderedComponent<EmulatorApp> app = Started();
        Open(app, first);
        app.WaitForAssertion(() => Assert.Equal(first, _host.OpenedRom));

        Ask(app, _rom);
        Assert.Equal([true], _host.Paused);
        app.Find("input[value='board-7']").Change(true);
        _dialog.SetResult("cancel");

        app.WaitForAssertion(() => Assert.Equal([true, false], _host.Paused));
        Assert.Equal(first, _host.OpenedRom);
        Assert.Contains("Board 2", app.Find(".profile-trigger").TextContent);
        Assert.DoesNotContain(_script.Invocations["storeSetting"], call => Equals(call.Arguments[0], _setting));
        Assert.Empty(app.FindAll(".status-message.error"));
    }

    [Fact]
    public void ASearchShortensTheListAndHidesWhatItDoesNotFind()
    {
        IRenderedComponent<EmulatorApp> app = Asked(_rom);
        app.Find("input[value='board-7']").Change(true);

        app.Find(".profile-search").Input("board 3");
        Assert.Equal("board-3", Assert.Single(app.FindAll(".profile-list input")).GetAttribute("value"));
        // A device out of sight is not opened by mistake.
        Assert.True(app.Find("#profile-dialog .primary").HasAttribute("disabled"));

        app.Find(".profile-search").Input("nothing");
        Assert.Contains(ProfileMessages.NoneFound, app.Find(".profile-list").TextContent);
        app.Find(".profile-search").Input("");
        Assert.True(app.Find("input[value='board-7']").HasAttribute("checked"));
        Assert.False(app.Find("#profile-dialog .primary").HasAttribute("disabled"));
        _dialog.SetResult("cancel");
    }

    [Fact]
    public void AnImportedProfileIsChosenInTheList()
    {
        IRenderedComponent<EmulatorApp> app = Asked(_rom);

        Import(app, Board("wrong", "Wrong chip", "nand"));
        app.WaitForAssertion(() => Assert.Contains("another kind of cartridge", app.Find(".profile-error").TextContent));
        Import(app, Board("mine", "Mine"));
        app.WaitForAssertion(() => Assert.Equal("imported:gpl951xx/mine", app.Find(".profile-list input[checked]").GetAttribute("value")));
        Assert.Null(_host.OpenedRom);
        app.Find("#profile-dialog .primary").Click();
        _dialog.SetResult("apply");

        app.WaitForAssertion(() => Assert.Equal("imported:gpl951xx/mine", _host.OpenedProfile));
        Assert.Contains(_script.Invocations["storeSetting"], call => call.Arguments.SequenceEqual([_setting, "imported:gpl951xx/mine"]));
    }

    [Fact]
    public async Task TheQuestionWaitsForAnImport()
    {
        IRenderedComponent<EmulatorApp> app = Asked(_rom);
        var importing = new TaskCompletionSource();
        _host.BeforeImport = importing.Task;

        // Handing over the file ends only with the import.
        Task handing = Task.Run(() => Import(app, Board("mine", "Mine")), Xunit.TestContext.Current.CancellationToken);
        app.WaitForAssertion(() => Assert.Equal("true", app.Find("#profile-dialog").GetAttribute("aria-busy")));
        Assert.True(app.Find("#profile-dialog button[value='cancel']").HasAttribute("disabled"));
        Assert.Equal("Open", app.Find("#profile-dialog .primary").TextContent);

        importing.SetResult();
        await handing;
        app.WaitForAssertion(() => Assert.Equal("false", app.Find("#profile-dialog").GetAttribute("aria-busy")));
        Assert.Equal("imported:gpl951xx/mine", app.Find(".profile-list input[checked]").GetAttribute("value"));
        _dialog.SetResult("cancel");
    }

    [Fact]
    public void AFileThatIsNoGameIsRefusedWithoutAQuestion()
    {
        IRenderedComponent<EmulatorApp> app = Started();

        Open(app, new byte[0x100000]);

        app.WaitForAssertion(() => Assert.Contains(ProfileMessages.NotRecognised, app.Find(".status-message.error").TextContent));
        Assert.Empty(_script.Invocations["showDialog"]);
        Assert.Null(_host.OpenedRom);
    }

    private IRenderedComponent<EmulatorApp> Asked(byte[] rom)
    {
        IRenderedComponent<EmulatorApp> app = Started();
        Ask(app, rom);
        return app;
    }

    // Opening the file ends only when the question is answered, and the dialog opens without another rendering.
    private void Ask(IRenderedComponent<EmulatorApp> app, byte[] rom)
    {
        _ = Task.Run(() => Open(app, rom), Xunit.TestContext.Current.CancellationToken);
        Assert.True(SpinWait.SpinUntil(() => _script.Invocations["showDialog"].Count == 1, TimeSpan.FromSeconds(10)));
    }

    private IRenderedComponent<EmulatorApp> Started()
    {
        _script.Setup<bool>("start", _ => true).SetResult(true);
        IRenderedComponent<EmulatorApp> app = Render<EmulatorApp>();
        app.WaitForAssertion(() => Assert.Contains("Ready when you are", app.Find(".status-message").TextContent));
        return app;
    }

    private static void Open(IRenderedComponent<EmulatorApp> app, byte[] rom)
    {
        app.FindComponents<InputFile>()[0].UploadFiles(InputFileContent.CreateFromBinary(rom, "game.bin"));
    }

    private static void Import(IRenderedComponent<EmulatorApp> app, string json)
    {
        app.FindComponents<FileButton>().Single(button => button.Instance.Label == "Import a device profile").FindComponent<InputFile>()
            .UploadFiles(InputFileContent.CreateFromText(json, "mine.json"));
    }

    private static string Setting(byte[] rom) => "profile:" + Convert.ToHexString(SHA256.HashData(rom));

    private static string Board(string id, string name, string cartridge = "spi") => $$$"""
        {"id":"{{{id}}}","name":"{{{name}}}","cartridge":"{{{cartridge}}}",
         "buttons":{"A":[{"port":"B","bit":0,"activeLow":true}]}}
        """;
}
