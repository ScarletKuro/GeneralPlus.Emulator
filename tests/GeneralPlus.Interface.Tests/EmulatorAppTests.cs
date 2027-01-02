// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Hosting;
using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GeneralPlus.Interface.Tests;

/// <summary>The interface against a recording host, with its page script mocked.</summary>
public sealed class EmulatorAppTests : IDisposable
{
    private const string ScriptPath = "./_content/GeneralPlus.Interface/js/interface.js";
    private readonly BunitContext _context = new();
    private readonly FakeEmulatorHost _host = new();
    private readonly BunitJSModuleInterop _script;

    public EmulatorAppTests()
    {
        _context.Services.AddSingleton<IEmulatorHost>(_host);
        _context.Services.AddSingleton<EmulatorClient>();
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _script = _context.JSInterop.SetupModule(ScriptPath);
        _script.Mode = JSRuntimeMode.Loose;
        // The player chose the device of the tests' ROMs earlier, unless a test says otherwise.
        _script.Setup<string?>("loadSetting", call => call.Arguments[0] is string name && name.StartsWith("profile:", StringComparison.Ordinal))
            .SetResult("chiikawa");
    }

    [Fact]
    public void StartingOffersCompiledCodeWhereTheHostCanRunIt()
    {
        IRenderedComponent<EmulatorApp> app = _context.Render<EmulatorApp>();

        app.WaitForAssertion(() => Assert.Contains("Ready when you are", app.Markup));
        Assert.Equal(true, _host.StartedWithCompiledCode);
        IElement toggle = CompiledCodeToggle(app);
        Assert.False(toggle.HasAttribute("disabled"));
        Assert.True(toggle.HasAttribute("checked"));
        _script.VerifyInvoke("start");
    }

    [Fact]
    public void AHostStartedForAGameOpensItResumesItsSaveAndLinks()
    {
        _script.Setup<string?>("loadSetting", _ => true).SetResult("tamagotchi-smart");
        _host.Launch = new HostLaunch("link.bin", [1, 2, 3], [4, 5], LinkMode.Join);
        _host.LinkResult = new LinkStatus(LinkState.Connected, "Linked");

        IRenderedComponent<EmulatorApp> app = _context.Render<EmulatorApp>();

        app.WaitForAssertion(() => Assert.Equal([4, 5], _host.ImportedSave));
        Assert.Equal([LinkMode.Join], _host.LinkModes);
        Assert.Equal([1, 2, 3], _host.OpenedRom);
        Assert.Equal("tamagotchi-smart", _host.OpenedProfile);
    }

    [Theory]
    [InlineData(".link-trigger")]
    [InlineData(".card-trigger")]
    [InlineData(".help-trigger")]
    [InlineData(".profile-trigger")]
    public async Task OpeningADialogLetsGoOfTheController(string trigger)
    {
        IRenderedComponent<EmulatorApp> app = Started();
        EmulatorClient client = _context.Services.GetRequiredService<EmulatorClient>();
        await app.InvokeAsync(() => client.OpenAsync("game.bin", new RomImage([1, 2, 3]), Profiles.Catalog(), "behero"));
        await app.InvokeAsync(() => client.OnController(new ControllerState(1 << (int)ControllerButton.A)));
        Assert.Equal((0, true), _host.Inputs[^1]);

        app.WaitForElement(trigger).Click();

        app.WaitForAssertion(() => Assert.Equal((0, false), _host.Inputs[^1]));
    }

    [Theory]
    [InlineData(DeviceMotionStatus.Enabled, "true")]
    [InlineData(DeviceMotionStatus.Unavailable, "false")]
    public async Task PhoneMotionIsAnOptionOfBoardsThatCanBeShakenAndRemembered(DeviceMotionStatus answer, string stored)
    {
        _script.Setup<string?>("loadSetting", _ => true).SetResult(null);
        _host.DeviceMotionResult = answer;
        IRenderedComponent<EmulatorApp> app = Started();
        Assert.Empty(app.FindAll(".motion-setting"));

        await app.InvokeAsync(() => _context.Services.GetRequiredService<EmulatorClient>()
            .OpenAsync("game.bin", new RomImage([1, 2, 3]), Profiles.Catalog(), "tamagotchi-smart"));
        app.WaitForElement(".motion-setting").Change(true);

        bool enabled = answer == DeviceMotionStatus.Enabled;
        app.WaitForAssertion(() => Assert.Equal(["deviceMotion", stored],
            _script.Invocations["storeSetting"][^1].Arguments.Take(2)));
        Assert.Equal(enabled, app.Find(".motion-setting").HasAttribute("checked"));
        Assert.Equal(enabled ? 1 : 0, app.FindAll(".motion-live").Count);
        Assert.Equal(!enabled, app.Markup.Contains("No motion sensor answered"));
    }

    [Theory]
    [InlineData("swipe", false, 1)]
    [InlineData("swipe", true, 1)]
    [InlineData("cancel", false, 0)]
    [InlineData("cancel", true, 0)]
    public async Task TheGameRunsOnWhileACardIsChosenAndASwipeResumesAPausedOne(string answer, bool paused, int swipes)
    {
        var dialog = _script.Setup<string>("showDialog", "card-dialog", ".card-trigger");
        IRenderedComponent<EmulatorApp> app = Started();
        EmulatorClient client = _context.Services.GetRequiredService<EmulatorClient>();
        await app.InvokeAsync(() => client.OpenAsync("game.bin", new RomImage([1, 2, 3]), Profiles.Catalog(), "behero"));
        app.WaitForElement(".card-trigger");
        await app.InvokeAsync(() => client.SetPaused(paused));
        app.Find(".card-trigger").Click();
        app.Find("#card-dialog .nfc-search").Input("134");
        // The reader is usable once the game has switched it on.
        Assert.True(app.Find(".barcode-swipe").HasAttribute("disabled"));
        await app.InvokeAsync(() => ((IEmulatorEvents)client).OnCardReader(true));
        app.WaitForAssertion(() => Assert.False(app.Find(".barcode-swipe").HasAttribute("disabled")));
        Assert.Equal(paused, client.Paused);

        dialog.SetResult(answer);

        app.WaitForAssertion(() => Assert.Equal(paused && swipes == 0, client.Paused));
        Assert.Equal(Enumerable.Repeat(new InputCommand("barcode.swipe", 134), swipes), _host.Commands);
    }

    [Fact]
    public async Task ATapOnShakeAsksForRememberedPhoneMotionAgain()
    {
        _script.Setup<string?>("loadSetting", "deviceMotion").SetResult("true");
        _host.DeviceMotionResult = DeviceMotionStatus.PermissionRequired;
        IRenderedComponent<EmulatorApp> app = Started();
        await app.InvokeAsync(() => _context.Services.GetRequiredService<EmulatorClient>()
            .OpenAsync("game.bin", new RomImage([1, 2, 3]), Profiles.Catalog(), "tamagotchi-smart"));
        IElement shake = app.WaitForElement("[aria-label='Hold to shake'].motion-waiting");
        Assert.Equal((DeviceMotionUse.Shake, false), _host.DeviceMotionChanges[^1]);

        _host.DeviceMotionResult = DeviceMotionStatus.Enabled;
        shake.Click();
        Assert.Equal((DeviceMotionUse.Shake, true), _host.DeviceMotionChanges[^1]);
        app.WaitForElement(".motion-live").Click();
        Assert.Equal(2, _host.DeviceMotionChanges.Count);
    }

    [Fact]
    public async Task EveryControlThePhoneWorksShowsItAndThePictureTurnsWithThePlayer()
    {
        _script.Setup<string?>("loadSetting", _ => true).SetResult(null);
        _host.DeviceMotionResult = DeviceMotionStatus.Enabled;
        IRenderedComponent<EmulatorApp> app = Started();
        EmulatorClient client = _context.Services.GetRequiredService<EmulatorClient>();
        await app.InvokeAsync(() => client.OpenAsync("game.bin", new RomImage([1, 2, 3]), Profiles.Catalog(), "punirunes-punistarz"));
        app.WaitForElement(".motion-setting");
        Assert.Empty(app.FindAll(".motion-live, .straighten"));
        app.Find(".motion-setting").Change(true);

        app.WaitForAssertion(() => Assert.Equal(3, app.FindAll(".motion-live").Count));
        Assert.Equal((DeviceMotionUse.Follow, true), _host.DeviceMotionChanges[^1]);
        app.Find(".straighten").Click();
        Assert.Contains(new InputCommand(InputActions.MotionPhone), _host.Commands);

        Assert.NotEmpty(app.FindAll(".finger-pad"));
        await app.InvokeAsync(() => ((IEmulatorEvents)client).OnTurnedOver(true));
        app.WaitForElement("canvas.turned-over");
        Assert.NotEmpty(app.FindAll(".hard-button"));
        // The button turns the device over again, which is the right way up.
        app.Find(".flip-toggle").Click();
        app.WaitForAssertion(() => Assert.NotEmpty(app.FindAll(".finger-pad")));
        Assert.NotEmpty(app.FindAll("canvas.turned-over"));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public void AHeldJoystickRepeatsOnlyWhenChosen(string? stored, bool repeats)
    {
        _script.Setup<string?>("loadSetting", _ => true).SetResult(null);
        _script.Setup<string?>("loadSetting", "joystickRepeat").SetResult(stored);

        IRenderedComponent<EmulatorApp> app = _context.Render<EmulatorApp>();

        app.WaitForAssertion(() => Assert.Equal(repeats, _script.VerifyInvoke("setJoystickRepeat").Arguments[0]));
    }

    [Fact]
    public void CompiledCodeTurnedOffBeforeStartsTheHostWithout()
    {
        _script.Setup<string?>("loadSetting", "compiledCode").SetResult("false");

        IRenderedComponent<EmulatorApp> app = _context.Render<EmulatorApp>();

        app.WaitForAssertion(() => Assert.Contains("Ready when you are", app.Markup));
        Assert.Equal(false, _host.StartedWithCompiledCode);
        Assert.False(CompiledCodeToggle(app).HasAttribute("checked"));
    }

    [Theory]
    [InlineData("hidden", false)]
    [InlineData("auto", true)]
    [InlineData("below", true)]
    [InlineData("overlay", true)]
    [InlineData(null, true)]
    public void AStoredControlSettingShowsOrHidesTheTouchControls(string? stored, bool shown)
    {
        _script.Setup<string?>("loadSetting", "controlLayout").SetResult(stored);

        IRenderedComponent<EmulatorApp> app = _context.Render<EmulatorApp>();

        app.WaitForAssertion(() => Assert.Contains("Ready when you are", app.Markup));
        Assert.Equal(shown, app.Find("#show-controls").HasAttribute("checked"));
        Assert.Equal(!shown, app.Find("main").ClassList.Contains("controls-hidden"));
    }

    [Fact]
    public void HidingTheTouchControlsIsRemembered()
    {
        IRenderedComponent<EmulatorApp> app = Started();

        app.Find("#show-controls").Change(false);

        Assert.Contains("controls-hidden", app.Find("main").ClassList);
        Assert.Contains(_script.Invocations["storeSetting"], call => call.Arguments is ["controlLayout", "hidden"]);

        app.Find("#show-controls").Change(true);

        Assert.DoesNotContain("controls-hidden", app.Find("main").ClassList);
        Assert.Contains(_script.Invocations["storeSetting"], call => call.Arguments is ["controlLayout", "auto"]);
    }

    [Fact]
    public void TurningCompiledCodeOffTellsTheHostAndRemembersIt()
    {
        IRenderedComponent<EmulatorApp> app = Started();

        CompiledCodeToggle(app).Change(false);

        Assert.Equal([false], _host.CompiledCode);
        _script.VerifyInvoke("storeSetting");
    }

    [Fact]
    public void AHostThatCannotCompileGraysTheOptionOut()
    {
        _host.CompiledCodeAvailable = false;

        IRenderedComponent<EmulatorApp> app = Started();

        Assert.True(CompiledCodeToggle(app).HasAttribute("disabled"));
        Assert.Contains("cannot run compiled game code", app.Markup);
    }

    [Fact]
    public void AWebPageStartsOutsideTheFullscreenLayout()
    {
        IRenderedComponent<EmulatorApp> app = Started();

        Assert.DoesNotContain("fullscreen-layout", app.Find("main").ClassName);
    }

    [Fact]
    public void ThePageEnteringFullscreenSwitchesTheLayout()
    {
        IRenderedComponent<EmulatorApp> app = Started();

        _context.Services.GetRequiredService<EmulatorClient>().OnFullscreenChanged(true);

        app.WaitForAssertion(() => Assert.Contains("fullscreen-layout", app.Find("main").ClassName));
    }

    [Fact]
    public void AnAppThatFillsTheScreenAlwaysUsesTheFullscreenLayout()
    {
        _host.FillsScreen = true;

        IRenderedComponent<EmulatorApp> app = Started();

        Assert.Contains("fullscreen-layout", app.Find("main").ClassName);
        Assert.Empty(app.FindAll("button[aria-label=\"Exit fullscreen\"]"));
        Assert.Empty(app.FindAll("button.fullscreen-action"));
    }

    [Fact]
    public void FilePickersFilterByExtensionWhereTheHostCan()
    {
        IRenderedComponent<EmulatorApp> app = Started();

        Assert.All(app.FindAll("input[type=file]"), input => Assert.NotNull(input.GetAttribute("accept")));
    }

    [Fact]
    public void FilePickersShowEveryFileWhereFilteringWouldHideGames()
    {
        _host.FiltersFilesByExtension = false;

        IRenderedComponent<EmulatorApp> app = Started();

        Assert.All(app.FindAll("input[type=file]"), input => Assert.Null(input.GetAttribute("accept")));
    }

    [Fact]
    public void AFailedStartShowsTheHostsMessage()
    {
        _host.StartFailure = "Device profiles could not be loaded: offline";

        IRenderedComponent<EmulatorApp> app = _context.Render<EmulatorApp>();

        app.WaitForAssertion(() => Assert.Contains("Device profiles could not be loaded: offline", app.Markup));
    }

    [Fact]
    public void OpeningARomSendsItToTheHostAndShowsItsControls()
    {
        IRenderedComponent<EmulatorApp> app = Started();
        byte[] rom = [1, 2, 3, 4];

        Open(app, rom);

        app.WaitForAssertion(() => Assert.Contains("touch-controls", app.Markup));
        Assert.Equal(rom, _host.OpenedRom);
        Assert.Contains("Playing the game", app.Markup);
        _script.VerifyInvoke("setGameKeys");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AHostWithItsOwnPickerOpensTheFileItGives(bool knowsSize)
    {
        byte[] rom = [1, 2, 3, 4];
        _host.PicksFiles = true;
        IRenderedComponent<EmulatorApp> app = Started();
        Assert.Empty(app.FindAll("input[type=file][aria-label*=ROM]"));

        // Going back from the picker changes nothing.
        await app.Find("button.choose-rom").ClickAsync(new());
        Assert.Null(_host.OpenedRom);
        Assert.DoesNotContain("could not be opened", app.Markup);

        _host.Picked = () => new HostFile("game.bin", knowsSize ? rom.Length : null, new MemoryStream(rom));
        await app.Find("button.choose-rom").ClickAsync(new());

        app.WaitForAssertion(() => Assert.Contains("touch-controls", app.Markup));
        Assert.Equal(rom, _host.OpenedRom);
    }

    [Fact]
    public async Task AFileTheHostCannotReadShowsWhy()
    {
        _host.PicksFiles = true;
        _host.Picked = () => throw new EmulatorHostException("It has gone.");
        IRenderedComponent<EmulatorApp> app = Started();

        await app.Find("button.choose-rom").ClickAsync(new());

        app.WaitForAssertion(() => Assert.Contains("could not be opened: It has gone.", app.Markup));
    }

    [Fact]
    public void AGameTheHostRefusesShowsWhy()
    {
        _host.OpenFailure = "Not a game image";
        IRenderedComponent<EmulatorApp> app = Started();

        Open(app, [1, 2, 3, 4]);

        app.WaitForAssertion(() => Assert.Contains("game.bin could not be opened: Not a game image", app.Markup));
        Assert.DoesNotContain("touch-controls", app.Markup);
    }

    [Fact]
    public void PausingAndMutingReachTheHost()
    {
        IRenderedComponent<EmulatorApp> app = Started();
        Open(app, [1, 2, 3, 4]);
        app.WaitForAssertion(() => Assert.Contains("touch-controls", app.Markup));

        app.Find("button[aria-label=Pause]").Click();
        app.Find(".sound-panel button[aria-label=Mute]").Click();

        Assert.Equal([true], _host.Paused);
        Assert.Equal([true], _host.Muted);
        Assert.Contains("Resume game", app.Markup);
    }

    [Fact]
    public void WithoutAChosenVolumeTheSoundStartsAtHalf()
    {
        IRenderedComponent<EmulatorApp> app = Started();
        Open(app, [1, 2, 3, 4]);

        app.WaitForAssertion(() => Assert.Equal("50%", app.Find(".sound-panel output").TextContent));
        Assert.Equal([0.25f], _host.Volumes);
        Assert.DoesNotContain(_script.Invocations["storeSetting"], call => call.Arguments[0] is "volume");
    }

    [Fact]
    public void TheVolumeIsSetWithTheSliderAndRemembered()
    {
        _script.Setup<string?>("loadSetting", "volume").SetResult("30");
        IRenderedComponent<EmulatorApp> app = Started();
        Open(app, [1, 2, 3, 4]);
        app.WaitForAssertion(() => Assert.Equal("30%", app.Find(".sound-panel output").TextContent));

        app.Find(".sound-panel input[type=range]").Input("80");
        Assert.Equal("80%", app.Find(".menu-sound output").TextContent);
        Assert.Equal(0.64f, _host.Volumes[^1], 0.001f);

        Assert.Contains(_script.Invocations["storeSetting"], call => call.Arguments is ["volume", "80"]);
    }

    [Fact]
    public void AVolumeRestoredWithTheKeyboardIsRemembered()
    {
        _script.Setup<string?>("loadSetting", "volume").SetResult("0");
        IRenderedComponent<EmulatorApp> app = Started();
        Open(app, [1, 2, 3, 4]);
        app.WaitForAssertion(() => Assert.Equal("0%", app.Find(".sound-panel output").TextContent));
        Assert.DoesNotContain(_script.Invocations["storeSetting"], call => call.Arguments[0] is "volume");

        _context.Services.GetRequiredService<EmulatorClient>().OnKey("KeyM", true, false);

        app.WaitForAssertion(() =>
            Assert.Contains(_script.Invocations["storeSetting"], call => call.Arguments is ["volume", "50"]));
    }

    [Fact]
    public void AStopReportedByTheHostShowsItsReason()
    {
        IRenderedComponent<EmulatorApp> app = Started();
        Open(app, [1, 2, 3, 4]);
        app.WaitForAssertion(() => Assert.Contains("touch-controls", app.Markup));
        IEmulatorEvents? events = _host.Events;
        Assert.NotNull(events);

        events.OnStopped("Unsupported instruction");

        app.WaitForAssertion(() => Assert.Contains("Emulation stopped: Unsupported instruction", app.Markup));
    }

    [Fact]
    public void ASaveThatCannotBeImportedShowsWhyBesideTheFaultThatStoppedTheGame()
    {
        IRenderedComponent<EmulatorApp> app = Started();
        Open(app, [1, 2, 3, 4]);
        app.WaitForAssertion(() => Assert.Contains("touch-controls", app.Markup));
        IEmulatorEvents? events = _host.Events;
        Assert.NotNull(events);
        events.OnStopped("Unsupported instruction");
        _host.ImportFailure = "It belongs to another game.";

        app.FindComponents<InputFile>().Single(input => input.Markup.Contains("Import save file"))
            .UploadFiles(InputFileContent.CreateFromBinary([1], "other.sav"));

        app.WaitForAssertion(() => Assert.Equal(
            "other.sav could not be imported: It belongs to another game. · Emulation stopped: Unsupported instruction",
            app.Find(".status-message").TextContent));
    }

    [Fact]
    public void StatisticsShowWhenPerformanceIsOn()
    {
        _script.Setup<string?>("loadSetting", "showFps").SetResult("true");
        IRenderedComponent<EmulatorApp> app = Started();
        Open(app, [1, 2, 3, 4]);
        app.WaitForAssertion(() => Assert.Contains("touch-controls", app.Markup));
        IEmulatorEvents? events = _host.Events;
        Assert.NotNull(events);

        events.OnStats(new EmulatorStats(29.5, 12.25, 20, 34, 0, 8));

        app.WaitForAssertion(() => Assert.Contains(29.5.ToString("F1"), app.Find(".performance").TextContent));
    }

    // Touches map over the picture's own shape, which the host reports once the game
    // has set its display size.
    [Fact]
    public void TouchMappingFollowsTheReportedScreenSize()
    {
        IRenderedComponent<EmulatorApp> app = Started();
        Open(app, [1, 2, 3, 4]);
        app.WaitForAssertion(() => Assert.Contains("touch-controls", app.Markup));
        IEmulatorEvents? events = _host.Events;
        Assert.NotNull(events);

        events.OnScreenSize(320, 240);

        app.WaitForAssertion(() => Assert.Equal("1.3333333333333333",
            app.Find("canvas").GetAttribute("data-touch-aspect")));
    }

    [Fact]
    public void AFailedExportShowsWhy()
    {
        _host.ExportFailure = "Storage is full";
        IRenderedComponent<EmulatorApp> app = Started();
        Open(app, [1, 2, 3, 4]);
        app.WaitForAssertion(() => Assert.Contains("touch-controls", app.Markup));

        app.FindAll("button.menu-action").Single(button => button.TextContent.Contains("Export save")).Click();

        app.WaitForAssertion(() => Assert.Contains("The save could not be exported: Storage is full", app.Markup));
    }

    [Fact]
    public void ThePreviousSaveIsOfferedOnlyWhereThereIsOne()
    {
        IRenderedComponent<EmulatorApp> app = Started();
        Open(app, [1, 2, 3, 4]);
        app.WaitForAssertion(() => Assert.Contains("Export save", app.Markup));
        Assert.DoesNotContain("Restore previous save", app.Markup);

        _host.HasPreviousSave = true;
        Open(app, [1, 2, 3, 5]);
        app.WaitForAssertion(() => Assert.Contains("Restore previous save", app.Markup));
        app.FindAll("button.menu-action").Single(button => button.TextContent.Contains("Restore previous save")).Click();

        app.WaitForAssertion(() => Assert.Equal(1, _host.PreviousSavesRestored));
        app.WaitForAssertion(() => Assert.Contains("Previous save restored", app.Markup));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AGameBeingOpenedShowsAndBlocksAnother(bool fails)
    {
        _host.Opening = new TaskCompletionSource<string?>();
        IRenderedComponent<EmulatorApp> app = Started();
        Assert.Empty(app.FindAll(".opening-overlay"));

        // The upload returns once the game has opened.
        Task upload = Task.Run(() => Open(app, new byte[3 * 1024 * 1024]), Xunit.TestContext.Current.CancellationToken);

        app.WaitForAssertion(() => Assert.Contains("Starting the game", app.Find(".opening-overlay").TextContent));
        Assert.True(SpinWait.SpinUntil(() => _host.OpenedRom is not null, TimeSpan.FromSeconds(10)));
        Assert.Contains("Opening game.bin", app.Find(".opening-overlay").TextContent);
        Assert.All(app.FindAll("input[type=file][aria-label*=ROM]"), input => Assert.True(input.HasAttribute("disabled")));

        if (fails)
        {
            _host.Opening.SetException(new EmulatorHostException("not a game"));
        }
        else
        {
            _host.Opening.SetResult("Started.");
        }

        await upload;
        app.WaitForAssertion(() => Assert.Empty(app.FindAll(".opening-overlay")));
        app.WaitForAssertion(() => Assert.Contains(fails ? "not a game" : "Started.", app.Find(".status-message").TextContent));
        Assert.All(app.FindAll("input[type=file][aria-label*=ROM]"), input => Assert.False(input.HasAttribute("disabled")));
    }

    [Fact]
    public void RestartIsOnlyOfferedForAnOpenGameAndExplainsItsConsequences()
    {
        IRenderedComponent<EmulatorApp> app = Started();
        Assert.Empty(app.FindAll("button[aria-controls=cold-boot-dialog]"));

        Open(app, [1, 2, 3, 4]);

        app.WaitForAssertion(() => Assert.Single(app.FindAll(".options-panel button[aria-controls=cold-boot-dialog]")));
        Assert.Contains("Flash progress is kept", app.Find("#cold-boot-description").TextContent);
        Assert.Contains("date and time", app.Find("#cold-boot-description").TextContent);
        Assert.True(app.Find("#cold-boot-dialog button[value=cancel]").HasAttribute("autofocus"));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ConfirmationPausesPlayAndRestoresThePreviousPauseState(bool confirmed, bool paused)
    {
        var confirmation = _script.Setup<bool>("confirmColdBoot");
        IRenderedComponent<EmulatorApp> app = Started();
        Open(app, [1, 2, 3, 4]);
        app.WaitForAssertion(() => Assert.Contains("touch-controls", app.Markup));
        if (paused)
        {
            app.Find("button[aria-label=Pause]").Click();
        }
        _host.Paused.Clear();

        app.Find("button[aria-controls=cold-boot-dialog]").Click();

        Assert.Equal([true], _host.Paused);
        Assert.Equal(0, _host.ColdBoots);
        Assert.True(app.Find("button[aria-controls=cold-boot-dialog]").HasAttribute("disabled"));
        confirmation.SetResult(confirmed);

        app.WaitForAssertion(() => Assert.Equal([true, paused], _host.Paused));
        Assert.Equal(confirmed ? 1 : 0, _host.ColdBoots);
        Assert.False(app.Find("button[aria-controls=cold-boot-dialog]").HasAttribute("disabled"));
        if (confirmed)
        {
            Assert.Contains("Device restarted (cold boot)", app.Markup);
        }
    }

    [Theory]
    [InlineData("cancel", 1, false)]
    [InlineData("discard", 1, true)]
    [InlineData("retry", 1, true)]
    [InlineData("retry", 2, true)]
    public void AGameThatCannotBeSavedIsOnlyReplacedAfterAsking(string answer, int failures, bool opened)
    {
        var question = _script.Setup<string>("showDialog", "unsaved-dialog", ".options-menu:not(.card-menu) > summary");
        question.SetResult(answer);
        IRenderedComponent<EmulatorApp> app = Started();
        Open(app, [1, 2, 3, 4]);
        app.WaitForAssertion(() => Assert.Contains("touch-controls", app.Markup));
        Assert.Empty(question.Invocations);
        _host.Paused.Clear();
        _host.SaveFailures = failures;

        Open(app, [5, 6, 7, 8]);

        app.WaitForAssertion(() => Assert.Equal(failures, question.Invocations.Count));
        app.WaitForAssertion(() => Assert.Equal(opened ? [5, 6, 7, 8] : [1, 2, 3, 4], _host.OpenedRom));
        // Each question holds the game and gives it back.
        Assert.Equal(Enumerable.Repeat(new[] { true, false }, failures).SelectMany(held => held), _host.Paused);
        Assert.DoesNotContain("Opening ", app.Markup);
    }

    [Fact]
    public void RestartFailureIsShownAndRestoresPlay()
    {
        _host.ColdBootFailure = "Device unavailable";
        _script.Setup<bool>("confirmColdBoot").SetResult(true);
        IRenderedComponent<EmulatorApp> app = Started();
        Open(app, [1, 2, 3, 4]);
        app.WaitForAssertion(() => Assert.Contains("touch-controls", app.Markup));

        app.Find("button[aria-controls=cold-boot-dialog]").Click();

        app.WaitForAssertion(() => Assert.Contains("The device could not be restarted: Device unavailable", app.Markup));
        Assert.Equal([true, false], _host.Paused);
    }

    [Fact]
    public void HelpExplainsTheOpenDeviceAndHoldsTheGame()
    {
        var dialog = _script.Setup<string>("showDialog", "help-dialog", ".help-trigger");
        IRenderedComponent<EmulatorApp> app = Started();
        Assert.Empty(app.FindAll(".help-trigger"));
        Open(app, [1, 2, 3, 4]);
        app.WaitForAssertion(() => Assert.Single(app.FindAll(".help-trigger")));
        _host.Paused.Clear();

        app.Find(".help-trigger").Click();

        Assert.Equal([true], _host.Paused);
        HandheldControls? device = _context.Services.GetRequiredService<EmulatorClient>().Controls;
        Assert.NotNull(device);
        string text = app.Find("#help-dialog").TextContent;
        Assert.Contains(device.Name, text, StringComparison.Ordinal);
        Assert.Contains(device.Definition.Help.Start, text, StringComparison.Ordinal);
        Assert.All(device.Definition.Help.Controls.Values, action => Assert.Contains(action, text, StringComparison.Ordinal));

        dialog.SetResult("close");
        app.WaitForAssertion(() => Assert.Equal([true, false], _host.Paused));
    }

    [Fact]
    public void HeaderAndOptionsOpenTheSamePickerWithoutChangingTheProfile()
    {
        var dialog = _script.Setup<string>("showDialog", "profile-dialog", ".profile-trigger", "chiikawa");
        IRenderedComponent<EmulatorApp> app = Started();
        Assert.Empty(app.FindAll(".profile-trigger"));
        Open(app, [1, 2, 3, 4]);
        app.WaitForAssertion(() => Assert.Single(app.FindAll(".profile-trigger")));
        Assert.Contains("Chiikawa", app.Find(".profile-trigger").TextContent);
        Assert.Single(app.FindAll(".options-panel .profile-setting"));

        app.Find(".profile-trigger").Click();

        Assert.Equal([true], _host.Paused);
        Assert.Equal("chiikawa", app.Find(".profile-list input[checked]").GetAttribute("value"));
        Assert.Empty(app.FindAll(".profile-list input[value='auto']"));
        Assert.Empty(_host.SelectedProfiles);
        dialog.SetResult("cancel");
        app.WaitForAssertion(() => Assert.Equal([true, false], _host.Paused));
        Assert.Empty(_host.SelectedProfiles);
    }

    [Fact]
    public void SelectingARadioDoesNothingUntilApplyAndRemembersOnlyThisRom()
    {
        byte[] rom = [1, 2, 3, 4];
        string setting = "profile:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(rom));
        var dialog = _script.Setup<string>("showDialog", "profile-dialog", ".profile-trigger", "chiikawa");
        IRenderedComponent<EmulatorApp> app = Started();
        Open(app, rom);
        app.WaitForAssertion(() => Assert.Single(app.FindAll(".profile-trigger")));
        app.Find(".profile-trigger").Click();
        var profile = Profiles.Alternate();
        Assert.Empty(app.FindAll(".profile-change-hint"));

        app.Find($".profile-list input[value='{profile.Id}']").Change(true);

        Assert.Empty(_host.SelectedProfiles);
        Assert.Contains("restarts the device", app.Find(".profile-change-hint").TextContent);
        app.Find("#profile-dialog .primary").Click();
        app.WaitForAssertion(() => Assert.Equal([profile.Id], _host.SelectedProfiles));
        Assert.Contains(_script.Invocations["storeSetting"], invocation => invocation.Arguments.SequenceEqual(new object[] { setting, profile.Id }));
        Assert.Contains(profile.Name, app.Find(".profile-trigger").TextContent);
        dialog.SetResult("apply");
        app.WaitForAssertion(() => Assert.Equal([true, false], _host.Paused));
    }

    [Fact]
    public void ProfileFailureStaysInTheDialogAndDoesNotSaveThePreference()
    {
        _host.ProfileFailure = "Storage full";
        var dialog = _script.Setup<string>("showDialog", "profile-dialog", ".profile-trigger", "chiikawa");
        IRenderedComponent<EmulatorApp> app = Started();
        Open(app, [1, 2, 3, 4]);
        app.WaitForAssertion(() => Assert.Single(app.FindAll(".profile-trigger")));
        app.Find(".profile-trigger").Click();
        var profile = Profiles.Alternate();
        app.Find($".profile-list input[value='{profile.Id}']").Change(true);

        app.Find("#profile-dialog .primary").Click();

        app.WaitForAssertion(() => Assert.Contains("Storage full", app.Find(".profile-error").TextContent));
        Assert.Equal([true], _host.Paused);
        Assert.DoesNotContain(_script.Invocations, invocation => invocation.Identifier == "closeDialog");
        dialog.SetResult("cancel");
    }

    [Fact]
    public void SavedProfilesAreLoadedPerRom()
    {
        byte[] rom = [1, 2, 3, 4];
        string setting = "profile:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(rom));
        var profile = Profiles.Alternate();
        _script.Setup<string?>("loadSetting", setting).SetResult(profile.Id);
        IRenderedComponent<EmulatorApp> app = Started();

        Open(app, rom);
        app.WaitForAssertion(() => Assert.Equal(profile.Id, _host.OpenedProfile));
        Open(app, [5, 6, 7]);
        app.WaitForAssertion(() => Assert.Equal("chiikawa", _host.OpenedProfile));
    }

    [Fact]
    public void ASavedStandInGivesWayToTheRomsNewProfile()
    {
        byte[] rom = [1, 2, 3, 4];
        string setting = "profile:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(rom));
        string hash = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(rom));
        const string buttons = "\"buttons\":{\"A\":[{\"port\":\"B\",\"bit\":0,\"activeLow\":true}]}";
        _host.Catalog = Devices.Profiles.DeviceProfileCatalog.Load(
        [
            ("gpl951xx/standin.json", $"{{\"id\":\"standin\",\"name\":\"Stand-in\",\"isDefault\":true,{buttons}}}"),
            ("gpl951xx/own.json", $"{{\"id\":\"own\",\"name\":\"Own board\",\"romSha1\":[\"{hash}\"],{buttons}}}"),
        ]);
        _script.Setup<string?>("loadSetting", setting).SetResult("standin");
        IRenderedComponent<EmulatorApp> app = Started();

        Open(app, rom);

        app.WaitForAssertion(() => Assert.Contains("This game now has its own device profile: Own board.",
            app.Find(".status-message").TextContent, StringComparison.Ordinal));
        Assert.Equal("auto", _host.OpenedProfile);
        Assert.Contains(_script.Invocations["storeSetting"], invocation => invocation.Arguments.SequenceEqual(new object[] { setting, "auto" }));
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private IRenderedComponent<EmulatorApp> Started()
    {
        IRenderedComponent<EmulatorApp> app = _context.Render<EmulatorApp>();
        app.WaitForAssertion(() => Assert.Contains("Ready when you are", app.Markup));
        return app;
    }

    private static void Open(IRenderedComponent<EmulatorApp> app, byte[] rom)
    {
        app.FindComponents<InputFile>()[0].UploadFiles(InputFileContent.CreateFromBinary(rom, "game.bin"));
    }

    private static IElement CompiledCodeToggle(IRenderedComponent<EmulatorApp> app)
    {
        IElement label = app.FindAll("label.toggle-setting").Single(label => label.TextContent.Contains("Compile game code"));
        IElement? input = label.QuerySelector("input");
        Assert.NotNull(input);
        return input;
    }
}
