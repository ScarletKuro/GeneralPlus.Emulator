// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Hosting;
using Xunit;

namespace GeneralPlus.Interface.Tests;

public sealed class EmulatorClientTests
{
    private readonly FakeEmulatorHost _host = new();

    [Fact]
    public async Task OnlyCardsOfTheDevicesReaderAreSwiped()
    {
        var client = new EmulatorClient(_host);
        await client.OpenAsync("game.bin", new RomImage([1, 2, 3]), Profiles.Catalog(), "pixel-stars-dreamhouse");
        client.Send(new InputCommand(InputActions.BarcodeSwipe, 1));
        Assert.Empty(_host.Commands);

        DeviceProfileCatalog reader = DeviceProfileCatalog.Load([("gpl951xx/reader.json", """
            {"id":"reader","name":"Reader","isDefault":true,
             "buttons":{"A":[{"port":"B","bit":2,"activeLow":true}]},
             "barcodeReader":{"signal":{"port":"B","bit":8,"activeLow":true},"items":["Card"],"kinds":[{"name":"Game","color":"#FFFFFF"}],
              "sets":[{"name":"One","kind":"Game","cards":[{"number":1,"name":"Ace"}]},{"name":"Two","kind":"Game","cards":[{"number":5,"name":"Ace"}]}]}}
            """)]);
        await client.OpenAsync("game.bin", new RomImage([1, 2, 3]), reader, reader.Fallback.Id);
        foreach (int value in new[] { 0, 2, 3, 5 })
        {
            client.Send(new InputCommand(InputActions.BarcodeSwipe, value));
        }
        Assert.Equal([new InputCommand(InputActions.BarcodeSwipe, 5)], _host.Commands);
    }

    [Theory]
    [InlineData("behero", InputActions.BarcodeSwipe)]
    [InlineData("scsa-d-ark", InputActions.NfcSlash)]
    public async Task ACardResumesAPausedGame(string profile, string action)
    {
        var client = new EmulatorClient(_host);
        await client.OpenAsync("game.bin", new RomImage([1, 2, 3]), Profiles.Catalog(), profile);
        client.SetPaused(true);
        client.Send(new InputCommand(action, 10000));
        Assert.True(client.Paused);
        Assert.Empty(_host.Commands);

        client.Send(new InputCommand(action, 1));

        Assert.False(client.Paused);
        Assert.False(_host.Paused[^1]);
        Assert.Equal([new InputCommand(action, 1)], _host.Commands);
    }

    [Fact]
    public async Task SwitchSelectionSurvivesInputReleaseAndResetsOnRestart()
    {
        var client = new EmulatorClient(_host);
        client.SelectAccessory(1);
        Assert.Empty(_host.AccessoryChoices);
        await client.OpenAsync("game.bin", new RomImage([1, 2, 3]), Profiles.Catalog(), "pixel-stars-dreamhouse");

        client.SelectAccessory(-1);
        client.SelectAccessory(2);
        client.SelectAccessory(1);
        client.SetInput(0, true);
        client.SetPaused(true);

        Assert.Equal([1], _host.AccessoryChoices);
        Assert.Equal(1, client.SelectedAccessory);
        await client.ColdBootAsync();
        Assert.Equal(0, client.SelectedAccessory);
    }

    [Fact]
    public async Task ADraggedStickIsShownWhenLetGoAndStartsOutsideAfterAChange()
    {
        var client = new EmulatorClient(_host);
        await client.OpenAsync("game.bin", new RomImage([1, 2, 3]), Profiles.Catalog(), "sumikko-catch");
        client.MoveAccessory(5);
        Assert.Empty(_host.Commands);
        client.SelectAccessory(1);
        int changes = 0;
        client.Changed += () => changes++;

        client.MoveAccessory(5, settled: false);
        client.MoveAccessory(5, settled: false);
        client.MoveAccessory(99, settled: false);
        Assert.Equal(0, changes);
        client.MoveAccessory(20);

        Assert.Equal(1, changes);
        Assert.Equal([5, 20], _host.Commands.Select(command => command.Value));
        client.SelectAccessory(2);
        Assert.Equal(0, client.AccessoryDepth);
    }

    [Fact]
    public async Task AnUnknownRomRunsOnlyWithAChosenProfile()
    {
        var catalog = Profiles.Catalog();
        var explicitProfile = catalog.Profiles.First(profile => profile != catalog.Fallback && catalog.Fallback.CanSwitchTo(profile) && profile.CardSlot is null);
        var client = new EmulatorClient(_host);
        await client.OpenAsync("game.bin", new RomImage([1, 2, 3]), catalog, explicitProfile.Id);

        Assert.Equal(explicitProfile.Id, _host.OpenedProfile);
        Assert.Same(explicitProfile, client.Controls);
        Assert.Null(client.AutomaticControls);
        Assert.False(client.CanApply("auto"));
        client.SetInput(0, true);
        ((IEmulatorEvents)client).OnStopped("Fault");
        await client.SelectProfileAsync(catalog.Fallback.Id);

        Assert.Equal([catalog.Fallback.Id], _host.SelectedProfiles);
        Assert.Equal([(0, true), (0, false)], _host.Inputs);
        Assert.Same(catalog.Fallback, client.Controls);
        Assert.Null(client.Error);
        await Assert.ThrowsAsync<InvalidDataException>(() => client.OpenAsync("game.bin", new RomImage([1, 2, 3]), catalog, "auto"));
    }

    /// <summary>A custom profile set need not mark a default board for every kind of cartridge.</summary>
    [Fact]
    public async Task AChosenProfileOpensACartridgeThatHasNoDefaultBoard()
    {
        static string Profile(string id, string isDefault, string cartridge) => $$$"""
            {"id":"{{{id}}}","name":"{{{id}}}","isDefault":{{{isDefault}}},"cartridge":"{{{cartridge}}}",
             "buttons":{"A":[{"port":"A","bit":1,"activeLow":true}]}}
            """;
        var catalog = DeviceProfileCatalog.Load([
            ("gpl162xx/first.json", Profile("first", "false", "spi")),
            ("gpl162xx/nand.json", Profile("nand", "true", "nand")),
            ("gpl162xx/second.json", Profile("second", "false", "spi"))]);
        var rom = new RomImage([.. "PGpssiipps"u8]);
        var client = new EmulatorClient(_host);

        Assert.Equal(new RememberedProfile("second"), RememberedProfile.Recall("second", catalog, rom));
        await client.OpenAsync("game.bin", rom, catalog, "second");

        Assert.Equal("second", client.Controls?.Id);
        Assert.Null(client.AutomaticControls);
    }

    [Fact]
    public async Task AFailedSelectionKeepsThePreviousProfileAndFault()
    {
        EmulatorClient client = await OpenedAsync();
        var previous = client.Controls;
        var other = Profiles.Catalog().Profiles.First(profile => profile.Id != previous!.Id);
        _host.ProfileFailure = "Card storage unavailable";
        ((IEmulatorEvents)client).OnStopped("Existing fault");

        await Assert.ThrowsAsync<EmulatorHostException>(() => client.SelectProfileAsync(other.Id));

        Assert.Same(previous, client.Controls);
        Assert.Equal(previous?.Id, client.ProfileSelection);
        Assert.Equal("Existing fault", client.Error);
    }

    [Fact]
    public async Task ChoosingTheDetectedProfileByHandKeepsTheGameAndItsFault()
    {
        byte[] rom = [1, 2, 3];
        var catalog = DeviceProfileCatalog.Load([("gpl951xx/own.json", $$$"""
            {"id":"own","name":"Own board","isDefault":true,"romSha1":["{{{Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(rom))}}}"],
             "buttons":{"A":[{"port":"B","bit":2,"activeLow":true}]}}
            """)]);
        var client = new EmulatorClient(_host);
        await client.OpenAsync("game.bin", new RomImage(rom), catalog, "auto");
        Assert.Equal("Automatic · Own board", client.ProfileSummary);
        ((IEmulatorEvents)client).OnStopped("Existing fault");

        await client.SelectProfileAsync("own");

        Assert.Equal("Existing fault", client.Error);
        Assert.Equal("own", client.ProfileSelection);
    }

    [Fact]
    public void InputsBeforeAGameOpensAreIgnored()
    {
        var client = new EmulatorClient(_host);

        client.SetInput(0, true);
        client.OnKey("ArrowLeft", true, false);

        Assert.Empty(_host.Inputs);
    }

    [Fact]
    public async Task KeyboardAndTouchHoldTheSameInputTogether()
    {
        EmulatorClient client = await OpenedAsync();
        int a = ButtonA(client);

        client.OnKey("KeyZ", true, false);
        client.SetInput(a, true);
        client.OnKey("KeyZ", false, false);

        // The touch press still holds it; only its release lets go.
        Assert.Equal([(a, true)], _host.Inputs);
        client.SetInput(a, false);
        Assert.Equal([(a, true), (a, false)], _host.Inputs);
    }

    [Fact]
    public async Task RepeatedKeysChangeNothing()
    {
        EmulatorClient client = await OpenedAsync();

        client.OnKey("KeyZ", true, false);
        client.OnKey("KeyZ", true, true);
        client.OnKey("Space", true, true);

        Assert.Equal([(ButtonA(client), true)], _host.Inputs);
        Assert.Empty(_host.Paused);
    }

    [Fact]
    public async Task SpacePausesAndMMutes()
    {
        EmulatorClient client = await OpenedAsync();

        client.OnKey("Space", true, false);
        client.OnKey("KeyM", true, false);
        client.OnKey("Space", true, false);

        Assert.Equal([true, false], _host.Paused);
        Assert.Equal([true], _host.Muted);
    }

    [Fact]
    public async Task TheVolumeEndsAMuteAndASilentGameIsHeardAgain()
    {
        EmulatorClient client = await OpenedAsync();
        client.ToggleSound();
        Assert.True(client.Silent);

        client.SetVolume(50);
        Assert.False(client.Silent);
        Assert.Equal([true, false], _host.Muted);

        client.SetVolume(-5);
        Assert.Equal(0, client.Volume);
        Assert.True(client.Silent);
        client.OnKey("KeyM", true, false);
        Assert.False(client.Silent);
        Assert.Equal(50, client.Volume);
        Assert.Equal([0.25f, 0, 0.25f], _host.Volumes);
    }

    [Fact]
    public async Task OpeningAnotherGameReleasesHeldInputs()
    {
        EmulatorClient client = await OpenedAsync();
        client.SetInput(0, true);

        await client.OpenAsync("game.bin", new RomImage([5, 6, 7, 8]), Profiles.Catalog(), Profiles.Catalog().Fallback.Id);

        Assert.Equal([(0, true), (0, false)], _host.Inputs);
    }

    [Fact]
    public async Task ColdBootReleasesInputsAndRecoversAStoppedSessionWithoutChangingPreferences()
    {
        EmulatorClient client = await OpenedAsync();
        client.SetInput(0, true);
        client.SetPaused(true);
        client.SetMuted(true);
        ((IEmulatorEvents)client).OnStopped("Unsupported instruction");
        ((IEmulatorEvents)client).OnStats(new EmulatorStats(30, 2, 4, 33, 0, 0));
        var controls = client.Controls;

        await client.ColdBootAsync();

        Assert.Equal(1, _host.ColdBoots);
        Assert.Equal([(0, true), (0, false)], _host.Inputs);
        Assert.Null(client.Error);
        Assert.Equal(default, client.Stats);
        Assert.Contains("Device restarted", client.Status);
        Assert.Same(controls, client.Controls);
        Assert.True(client.Paused);
        Assert.True(client.Muted);
    }

    [Fact]
    public async Task AFailedColdBootPreservesTheExistingFault()
    {
        EmulatorClient client = await OpenedAsync();
        ((IEmulatorEvents)client).OnStopped("Existing fault");
        _host.ColdBootFailure = "Restart failed";

        await Assert.ThrowsAsync<EmulatorHostException>(() => client.ColdBootAsync());

        Assert.Equal("Existing fault", client.Error);
    }

    [Fact]
    public async Task AGameThatCannotBeOpenedLeavesTheFaultOfTheOpenOne()
    {
        EmulatorClient client = await OpenedAsync();
        ((IEmulatorEvents)client).OnStopped("Existing fault");
        _host.OpenFailure = "Not a game";

        await Assert.ThrowsAsync<EmulatorHostException>(() => client.OpenAsync("other.bin", new RomImage([4, 5, 6]), Profiles.Catalog(), Profiles.Catalog().Fallback.Id));

        Assert.Equal("Existing fault", client.Error);
        _host.OpenFailure = null;
        await client.OpenAsync("other.bin", new RomImage([4, 5, 6]), Profiles.Catalog(), Profiles.Catalog().Fallback.Id);
        Assert.Null(client.Error);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFaultOfTheRunningGameOutlivesAFailedReplacement(bool stoppedBefore)
    {
        EmulatorClient client = await OpenedAsync();
        if (stoppedBefore)
        {
            ((IEmulatorEvents)client).OnStopped("Existing fault");
        }
        _host.Opening = new TaskCompletionSource<string?>();

        Task<bool> opening = client.OpenAsync("other.bin", new RomImage([4, 5, 6]), Profiles.Catalog(), Profiles.Catalog().Fallback.Id);
        ((IEmulatorEvents)client).OnStopped("New fault");
        _host.Opening.SetException(new EmulatorHostException("Not a game"));
        await Assert.ThrowsAsync<EmulatorHostException>(() => opening);

        Assert.Equal("New fault", client.Error);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFaultOfTheRestartedDeviceIsKept(bool otherProfile)
    {
        EmulatorClient client = await OpenedAsync();
        ((IEmulatorEvents)client).OnStopped("Existing fault");
        _host.Restarted = () => ((IEmulatorEvents)client).OnStopped("New fault");

        await (otherProfile
            ? client.SelectProfileAsync(Profiles.Catalog().Profiles.First(profile => client.RestartsDevice(profile.Id)).Id)
            : client.ColdBootAsync());

        Assert.Equal("New fault", client.Error);
    }

    [Fact]
    public async Task AFaultOfTheGameBeingOpenedReplacesTheOldOne()
    {
        EmulatorClient client = await OpenedAsync();
        ((IEmulatorEvents)client).OnStopped("Existing fault");
        _host.Opening = new TaskCompletionSource<string?>();

        Task<bool> opening = client.OpenAsync("other.bin", new RomImage([4, 5, 6]), Profiles.Catalog(), Profiles.Catalog().Fallback.Id);
        ((IEmulatorEvents)client).OnStopped("New fault");
        _host.Opening.SetResult("Started.");
        await opening;

        Assert.Equal("New fault", client.Error);
    }

    [Fact]
    public async Task TheGameKeysAreTheOnesTheControlsUse()
    {
        EmulatorClient client = await OpenedAsync();
        Assert.NotNull(client.Controls);

        string[] keys = KeyboardMap.GameKeys(client.Controls);

        Assert.All(keys, code => Assert.True(KeyboardMap.IsGameKey(code, client.Controls)));
        Assert.Contains("KeyZ", keys);
    }

    [Fact]
    public async Task ASwordFollowsItsControlsAndIsPulledOutForAnother()
    {
        EmulatorClient client = await OpenedAsync("kenshi-no-michi");
        Assert.Equal([new InputCommand("sword.select", 1)], _host.Commands);
        _host.Commands.Clear();

        client.OnKey("Digit2", true, false);
        client.OnKey("Digit2", true, true);
        client.Slide(12, settled: false);
        client.Slide(12);
        client.Slide(1000);
        client.Send(new InputCommand("motion.throw"));
        client.OnKey("Digit3", true, false);

        Assert.Equal([new("sword.select", 2), new("sword.depth", 12), new("sword.depth", 36), new("sword.depth", 0),
            new("sword.select", 3)], _host.Commands);
        Assert.Equal((3, 0), (client.Sword, client.SwordDepth));
        client.OnKey("KeyV", true, false);
        client.OnKey("KeyV", false, false);
        Assert.Equal([(3, true), (3, false)], _host.Inputs);
        Assert.Equal(0, client.SwordDepth);
        // The keys point the way the sword moves: to the left is in.
        client.OnKey("ArrowLeft", true, false);
        await Task.Delay(200, TestContext.Current.CancellationToken);
        client.OnKey("ArrowLeft", false, false);
        Assert.InRange(client.SwordDepth, 2, 30);
        await client.ColdBootAsync();
        Assert.Equal((1, 0), (client.Sword, client.SwordDepth));
    }

    // A lid stays shut until it is opened or its button springs it open.
    [Fact]
    public async Task ALidOpensWithItsKeyOrTheButtonThatReleasesIt()
    {
        EmulatorClient client = await OpenedAsync("monster-ball");
        client.OnKey("KeyF", true, false);
        client.OnKey("KeyF", false, false);
        Assert.Equal(1, client.SelectedAccessory);
        client.OnKey("KeyZ", true, false);
        Assert.Equal(1, client.SelectedAccessory);
        client.OnKey("KeyX", true, false);
        Assert.Equal(0, client.SelectedAccessory);
        client.OnKey("KeyF", true, false);
        client.OnKey("KeyF", false, false);
        client.OnKey("KeyF", true, false);
        Assert.Equal(0, client.SelectedAccessory);
    }

    [Fact]
    public async Task ALeanedDeviceTurnsOverWithItsKeyAndKeepsItsCover()
    {
        EmulatorClient client = await OpenedAsync("sumikko-friend");
        client.SelectAccessory(1);
        client.OnKey("KeyF", true, false);
        client.OnKey("KeyF", false, false);
        Assert.True(client.Flipped);
        Assert.Equal(1, client.SelectedAccessory);
        client.OnKey("KeyF", true, false);
        Assert.False(client.Flipped);
    }

    [Fact]
    public async Task GesturesStartOncePerPressAndNotWhilePaused()
    {
        EmulatorClient client = await OpenedAsync("monster-ball-mecha-nage");
        client.OnKey("KeyB", true, false);
        client.OnKey("KeyB", true, true);
        client.OnKey("KeyB", false, false);
        client.OnKey("KeyN", true, false);
        client.OnKey("KeyJ", true, false);
        client.SetPaused(true);
        client.OnKey("KeyN", true, false);
        client.OnKey("KeyJ", true, false);
        Assert.Equal([new InputCommand("motion.shake"), new InputCommand("motion.throw"), new InputCommand("motion.jump")], _host.Commands);
    }

    [Fact]
    public async Task AMatIsJumpedOnAndLeftWithItsKeysButNotWhilePaused()
    {
        EmulatorClient client = await OpenedAsync("fun-2-learn-smart-fit-park");
        client.OnKey("KeyJ", true, false);
        client.OnKey("KeyJ", true, true);
        client.OnKey("KeyJ", false, false);
        client.OnKey("KeyH", true, false);
        client.SetPaused(true);
        client.OnKey("KeyH", true, false);
        Assert.Equal([new InputCommand("mat.jump"), new InputCommand("mat.home")], _host.Commands);
    }

    // Turning over lets go of everything held; the lean follows its keys and ends with the game's.
    [Fact]
    public async Task ADevicePlayedBothWaysUpIsTurnedAndLeaned()
    {
        EmulatorClient client = await OpenedAsync("punirunes-punistarz");
        client.OnKey("KeyE", true, false);
        client.OnKey("KeyQ", true, false);
        client.OnKey("KeyE", false, false);
        client.OnKey("KeyV", true, false);
        client.OnKey("KeyF", true, false);
        client.OnKey("KeyF", true, true);
        client.OnKey("KeyN", true, false);

        Assert.True(client.Flipped);
        Assert.Equal([new("motion.tilt", 100), new("motion.tilt", 0), new("motion.tilt", -100), new("motion.tilt", 0),
            new("motion.flip", 1)], _host.Commands);
        Assert.Equal([(3, true), (3, false)], _host.Inputs);
        client.SetTilt(140);
        Assert.Equal(100, client.Tilt);
        await client.ColdBootAsync();
        Assert.Equal((false, 0), (client.Flipped, client.Tilt));
    }

    [Fact]
    public async Task OnlyDevicesThatLeanOrSteerTakeATilt()
    {
        EmulatorClient client = await OpenedAsync("bikini-bottom-500");
        client.SetTilt(-35);
        Assert.Equal([new("motion.tilt", -35)], _host.Commands);

        await client.SelectProfileAsync("behero");
        _host.Commands.Clear();
        client.SetTilt(50);
        Assert.Empty(_host.Commands);
    }

    [Fact]
    public async Task KeysAndTriggersMoveOneNotchFromThePositionLeftByTouch()
    {
        EmulatorClient client = await OpenedAsync("plarail-shinkansen-plus");
        _host.Commands.Clear();
        client.Send(new InputCommand(InputActions.Power, 1));
        client.OnKey("KeyS", true, false);
        client.OnKey("KeyS", true, true);
        client.OnKey("KeyS", false, false);
        var pull = new ControllerState(1 << (int)ControllerButton.RightTrigger);
        client.OnController(pull);
        client.OnController(pull);
        client.OnController(default);
        client.OnKey("ArrowDown", true, false);
        client.OnKey("ArrowDown", false, false);
        Assert.Equal(2, client.Power);
        Assert.Equal(1, client.Brake);
        Assert.Equal([new InputCommand(InputActions.Power, 1), new InputCommand(InputActions.Brake, 1),
            new InputCommand(InputActions.Power, 2)], _host.Commands);
    }

    [Fact]
    public async Task AGearLeverIsSteppedByKeysAndShouldersAndStartsAgainWithTheDevice()
    {
        EmulatorClient client = await OpenedAsync("boku-wa-tomica-driver");
        Assert.Equal(1, client.Gear);
        _host.Commands.Clear();
        foreach (string key in new[] { "ArrowUp", "ArrowUp", "ArrowDown" })
        {
            client.OnKey(key, true, false);
            client.OnKey(key, true, true);
            client.OnKey(key, false, false);
        }
        client.OnController(new ControllerState(1 << (int)ControllerButton.LeftShoulder));
        client.OnController(default);
        Assert.Equal([new(InputActions.Gear, 0), new(InputActions.Gear, 1), new InputCommand(InputActions.Gear, 2)], _host.Commands);
        client.Send(new InputCommand(InputActions.Gear, 3));
        Assert.Equal(2, client.Gear);
        Assert.Empty(_host.Inputs);

        await client.ColdBootAsync();
        Assert.Equal(1, client.Gear);
        client.SetTilt(-100);
        Assert.Equal(new InputCommand(InputActions.MotionTilt, -100), _host.Commands[^1]);
    }

    [Fact]
    public async Task KeysSwingASwordOnceAndSpinItWhileHeld()
    {
        EmulatorClient client = await OpenedAsync("power-rangers-force-in-time");
        _host.Commands.Clear();
        _host.Inputs.Clear();

        foreach (string key in new[] { "KeyA", "KeyD", "KeyW", "KeyS" })
        {
            client.OnKey(key, true, false);
            client.OnKey(key, true, true);
            client.OnKey(key, false, false);
        }
        Assert.Equal([.. Enumerable.Range(0, 4).Select(side => new InputCommand(InputActions.MotionSwing, side))], _host.Commands);
        client.OnKey("KeyR", true, false);
        client.OnKey("KeyR", false, false);
        Assert.Equal([(KeyboardMap.MotionHold, true), (KeyboardMap.MotionHold, false)], _host.Inputs);

        client.SetPaused(true);
        client.Send(new InputCommand(InputActions.MotionSwing));
        Assert.Equal(4, _host.Commands.Count);

        // The keys do nothing on other devices.
        await client.SelectProfileAsync("behero");
        Assert.NotNull(client.Controls);
        Assert.DoesNotContain("KeyW", KeyboardMap.GameKeys(client.Controls));
    }

    [Fact]
    public async Task DownPullsASteeringWheelOncePerPress()
    {
        EmulatorClient client = await OpenedAsync("bikini-bottom-500");
        Assert.NotNull(client.Controls);
        Assert.Contains("ArrowDown", KeyboardMap.GameKeys(client.Controls));
        Assert.DoesNotContain("ArrowUp", KeyboardMap.GameKeys(client.Controls));
        _host.Commands.Clear();
        _host.Inputs.Clear();

        client.OnKey("ArrowDown", true, false);
        client.OnKey("ArrowDown", true, true);
        client.OnKey("ArrowDown", false, false);
        Assert.Equal([new(InputActions.MotionShake)], _host.Commands);
        client.OnKey("ArrowDown", true, false);
        Assert.Equal(2, _host.Commands.Count);
        Assert.Empty(_host.Inputs);

        // Down stays a direction on other devices.
        await client.SelectProfileAsync("behero");
        client.OnKey("ArrowDown", true, false);
        Assert.Equal((KeyboardMap.FirstDirection + 3, true), _host.Inputs[^1]);
    }

    // A key held since before the device was turned over no longer counts when it comes up.
    [Fact]
    public async Task ReleasingAKeyFromBeforeTurningOverLeavesNewHoldsAlone()
    {
        EmulatorClient client = await OpenedAsync("punirunes-punistarz");
        client.OnKey("KeyV", true, false);
        client.OnKey("KeyQ", true, false);
        client.Flip(true);
        _host.Inputs.Clear();
        client.SetInput(KeyboardMap.FingerContact, true);
        client.SetTilt(40);
        client.OnKey("KeyV", false, false);
        client.OnKey("KeyQ", false, false);
        Assert.Equal([(KeyboardMap.FingerContact, true)], _host.Inputs);
        Assert.Equal(40, client.Tilt);
        client.SetInput(KeyboardMap.FingerContact, false);
        Assert.Equal((KeyboardMap.FingerContact, false), _host.Inputs[^1]);

        // The other way round: an old on-screen press does not end a key's hold.
        client.SetInput(KeyboardMap.FingerContact, true);
        client.Flip(false);
        client.OnKey("KeyV", true, false);
        client.SetInput(KeyboardMap.FingerContact, false);
        Assert.Equal((KeyboardMap.FingerContact, true), _host.Inputs[^1]);
    }

    // The input Z drives: button A, which every profile has.
    private static int ButtonA(EmulatorClient client)
    {
        Assert.NotNull(client.Controls);
        int input = KeyboardMap.InputFor("KeyZ", client.Controls);
        Assert.True(input >= 0);
        return input;
    }

    [Fact]
    public async Task MicrophoneKeyboardAndTouchShareAHoldAndReleaseOnGameChange()
    {
        const string definition = """
            {
              "id":"audio-board", "name":"Audio board", "isDefault":true,
              "buttons":{"A":[{"port":"B","bit":5,"activeLow":true}]},
              "microphone":{"level":30000},
              "lever":{
                "left":[{"port":"B","bit":4,"activeLow":true}],
                "right":[{"port":"B","bit":3,"activeLow":true}]
              }
            }
            """;
        var catalog = DeviceProfileCatalog.Load([("gpl951xx/board.json", definition)]);
        var client = new EmulatorClient(_host);
        await client.OpenAsync("game.bin", new RomImage([1, 2, 3]), catalog, catalog.Fallback.Id);
        Assert.NotNull(client.Controls);
        Assert.Contains("KeyB", KeyboardMap.GameKeys(client.Controls));
        client.OnKey("KeyB", true, false);
        client.OnKey("KeyB", true, true);
        client.SetInput(KeyboardMap.Microphone, true);
        client.OnKey("KeyB", false, false);
        Assert.Equal([(8, true)], _host.Inputs);
        client.SetInput(KeyboardMap.Microphone, false);
        Assert.Equal([(8, true), (8, false)], _host.Inputs);
        client.OnKey("KeyB", true, false);
        await client.OpenAsync("game.bin", new RomImage([4, 5, 6]), catalog, catalog.Fallback.Id);
        Assert.Equal([(8, true), (8, false), (8, true), (8, false)], _host.Inputs);
    }

    [Fact]
    public async Task ScreenContactIsValidatedAndReleasedBeforeOpeningAnotherGame()
    {
        var catalog = DeviceProfileCatalog.Load([("gpl951xx/screen.json", """
            {"id":"screen-board","name":"Screen board","isDefault":true,
             "buttons":{"B":[{"port":"B","bit":2,"activeLow":true}]},
             "touchScreen":{"channels":[8,9,11,10]}}
            """)]);
        var client = new EmulatorClient(_host);
        client.SetTouchRegion(1);
        Assert.Empty(_host.TouchRegions);
        await client.OpenAsync("game.bin", new RomImage([1, 2, 3]), catalog, catalog.Fallback.Id);
        client.SetTouchRegion(1);
        client.SetTouchRegion(4);
        client.SetTouchRegion(5);
        client.SetTouchRegion(-1);
        await client.OpenAsync("game.bin", new RomImage([4, 5, 6]), catalog, catalog.Fallback.Id);
        Assert.Equal([1, 4, 0], _host.TouchRegions);
    }

    [Fact]
    public async Task WantedMovementSensorsStartOnlyWithABoardThatCanBeShaken()
    {
        _host.DeviceMotionResult = DeviceMotionStatus.Enabled;
        var client = new EmulatorClient(_host) { UseDeviceMotion = true };

        await client.OpenAsync("game.bin", new RomImage([1, 2, 3]), Profiles.Catalog(), "tamagotchi-smart");
        Assert.Equal((DeviceMotionUse.Shake, false), _host.DeviceMotionChanges[^1]);
        Assert.Equal(DeviceMotionStatus.Enabled, client.DeviceMotion);

        await client.OpenAsync("game.bin", new RomImage([1, 2, 3]), Profiles.Catalog(), "sumikko-dx");
        Assert.Equal((DeviceMotionUse.Follow, false), _host.DeviceMotionChanges[^1]);

        await client.OpenAsync("game.bin", new RomImage([1, 2, 3]), Profiles.Catalog(), "punirunes");
        Assert.Equal((DeviceMotionUse.None, false), _host.DeviceMotionChanges[^1]);
        Assert.True(client.UseDeviceMotion);
    }

    [Fact]
    public async Task MovementSensorsStartOnlyWhenTurnedOnAndManualHoldSurvivesSensorToggling()
    {
        var catalog = DeviceProfileCatalog.Load([("gpl951xx/movement.json", """
            {"id":"movement-board","name":"Movement board","isDefault":true,
             "buttons":{"B":[{"port":"B","bit":2,"activeLow":true}]},
             "motionContact":{"signals":[{"port":"A","bit":0,"activeLow":true}]}}
            """)]);
        _host.DeviceMotionResult = DeviceMotionStatus.Enabled;
        var client = new EmulatorClient(_host);
        await client.OpenAsync("game.bin", new RomImage([1, 2, 3]), catalog, catalog.Fallback.Id);
        Assert.Equal(DeviceMotionStatus.Unavailable, client.DeviceMotion);
        Assert.Equal([(DeviceMotionUse.None, false)], _host.DeviceMotionChanges);
        await client.SetDeviceMotionAsync(true);
        Assert.Equal(DeviceMotionStatus.Enabled, client.DeviceMotion);
        Assert.Equal((DeviceMotionUse.Shake, true), _host.DeviceMotionChanges[^1]);
        client.OnKey("KeyR", true, false);
        client.SetInput(9, true);
        client.OnKey("KeyR", false, false);
        Assert.Equal([(9, true)], _host.Inputs);
        await client.SetDeviceMotionAsync(false);
        Assert.Equal(DeviceMotionStatus.Unavailable, client.DeviceMotion);
        Assert.Equal((DeviceMotionUse.None, true), _host.DeviceMotionChanges[^1]);
        client.SetInput(9, false);
        Assert.Equal([(9, true), (9, false)], _host.Inputs);
        await client.OpenAsync("game.bin", new RomImage([4, 5, 6]), Profiles.Catalog(), Profiles.Catalog().Fallback.Id);
        client.OnKey("KeyR", true, false);
        Assert.Equal(2, _host.Inputs.Count);
    }

    [Fact]
    public async Task CardStateRefreshesOnOpenImportAndCardOperationsAndClearsOnGameChange()
    {
        var catalog = DeviceProfileCatalog.Load([("gpl951xx/card.json", """
            {"id":"card-board","name":"Card board","isDefault":true,
             "buttons":{"B":[{"port":"B","bit":2,"activeLow":true}]},
             "cardSlot":{"chipSelect":{"port":"C","bit":12,"activeLow":true},"signatures":[{"offset":16,"text":"CARD"}]}}
            """)]);
        var client = new EmulatorClient(_host);
        _host.CardResult = new([], "hash", "card.bin");
        await client.OpenAsync("game.bin", new RomImage([1, 2, 3]), catalog, catalog.Fallback.Id);
        Assert.Equal("card.bin", client.Cards.InsertedName);
        Assert.Equal(Devices.CardOperation.List, _host.CardCommands[^1].Operation);
        await client.ImportSaveAsync([1]);
        Assert.Equal(2, _host.CardCommands.Count);
        _host.CardResult = new([], null, null);
        await client.CardAsync(new(Devices.CardOperation.Eject));
        Assert.Null(client.Cards.InsertedHash);
        await client.OpenAsync("game.bin", new RomImage([4]), Profiles.Catalog(), Profiles.Catalog().Fallback.Id);
        Assert.Empty(client.Cards.Cards);
        await Assert.ThrowsAsync<EmulatorHostException>(() => client.CardAsync(new(Devices.CardOperation.Import)));
    }

    private async Task<EmulatorClient> OpenedAsync(string profile = "chiikawa")
    {
        var client = new EmulatorClient(_host);
        await client.OpenAsync("game.bin", new RomImage([1, 2, 3, 4]), Profiles.Catalog(), profile);
        return client;
    }

    [Fact]
    public async Task LinkRequestsReachTheHostAndItsStatusIsShown()
    {
        var client = new EmulatorClient(_host);
        await client.OpenAsync("game.bin", new RomImage([1, 2, 3]), Profiles.Catalog(), "tamagotchi-smart");

        await client.LinkAsync(LinkMode.Host);
        Assert.Equal([LinkMode.Host], _host.LinkModes);
        Assert.Equal(_host.LinkResult, client.Link);

        var connected = new LinkStatus(LinkState.Connected, "Linked");
        ((IEmulatorEvents)client).OnLinkStatus(connected);
        Assert.Equal(connected, client.Link);
    }

    [Fact]
    public async Task DevicesWithoutALinkRefuseToLink()
    {
        var client = new EmulatorClient(_host);
        await client.OpenAsync("game.bin", new RomImage([1, 2, 3]), Profiles.Catalog(), "pixel-stars-dreamhouse");

        await Assert.ThrowsAsync<EmulatorHostException>(() => client.LinkAsync(LinkMode.Join));
        Assert.Empty(_host.LinkModes);
    }
}
