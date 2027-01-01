// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Hosting;
using Xunit;

namespace GeneralPlus.Interface.Tests;

/// <summary>Playing with a game controller.</summary>
public sealed class ControllerTests
{
    private readonly FakeEmulatorHost _host = new();

    private async Task<EmulatorClient> OpenAsync(string profile)
    {
        var client = new EmulatorClient(_host);
        await ((IEmulatorHost)_host).StartAsync(client, false);
        await client.OpenAsync("game.bin", new RomImage([1, 2, 3]), Profiles.Catalog(), profile);
        return client;
    }

    private static ControllerState Holding(params ControllerButton[] buttons)
    {
        return new ControllerState(buttons.Aggregate(0, (held, button) => held | (1 << (int)button)));
    }

    /// <summary>Whatever the keyboard does, a controller does too; it steps through what digits choose.</summary>
    [Fact]
    public void EveryDevicesControlsAreOnTheController()
    {
        foreach (HandheldControls device in Profiles.Catalog().Profiles)
        {
            var map = ControllerMap.For(device);
            string[] keys = [.. KeyboardMap.GameKeys(device).Where(code => !code.StartsWith("Digit", StringComparison.Ordinal))];
            bool chooses = device.Selector is not null || device.Sword is not null;
            // The right stick swings a sword.
            ControllerButton[] sides = map.SwingsWithStick ? [ControllerButton.Left, ControllerButton.Right, ControllerButton.Up, ControllerButton.Down] : [];
            string[] missing = [.. keys.Except(map.Codes.Values).Except(sides.Select(ControllerMap.SwingCodeFor)).Where(code => !(chooses && KeyboardMap.IsToggle(code, device)))];

            Assert.True(missing.Length == 0, $"{device.Id} has no controller button for {string.Join(", ", missing)}");
            Assert.True(!chooses || map.Codes.Values.Contains(ControllerMap.NextAccessory), $"{device.Id} cannot choose its accessory");
            Assert.Equal(map.Codes.Count, map.Codes.Values.Distinct().Count());
            Assert.False(map.Codes.ContainsKey(ControllerButton.Start));
        }
    }

    [Theory]
    [InlineData("tamagotchi-smart", ControllerButton.A, "KeyX")] // its only button
    [InlineData("sumikko-gacha", ControllerButton.A, "KeyX")] // the middle of three confirms
    [InlineData("sumikko-gacha", ControllerButton.B, "KeyC")]
    [InlineData("behero", ControllerButton.A, "KeyZ")] // a console goes by its letters
    [InlineData("behero", ControllerButton.X, "KeyV")] // the button marked X
    [InlineData("gormiti-game-arena", ControllerButton.Select, "KeyV")] // the game's own start button
    [InlineData("bikini-bottom-500", ControllerButton.A, "KeyZ")] // a wheel is held like a console
    [InlineData("bikini-bottom-500", ControllerButton.B, "KeyX")]
    [InlineData("boku-wa-tomica-driver", ControllerButton.A, "KeyZ")]
    [InlineData("boku-wa-tomica-driver", ControllerButton.RightShoulder, "ArrowUp")] // the next gear
    [InlineData("fun-2-learn-smart-fit-park", ControllerButton.A, "KeyZ")]
    [InlineData("fun-2-learn-smart-fit-park", ControllerButton.RightTrigger, "KeyJ")]
    [InlineData("fun-2-learn-smart-fit-park", ControllerButton.Select, "KeyH")] // the device's home button
    [InlineData("3-in-1-smart-sports", ControllerButton.A, "KeyZ")] // swings
    [InlineData("3-in-1-smart-sports", ControllerButton.RightTrigger, ControllerMap.NextAccessory)]
    [InlineData("scsa-d-ark", ControllerButton.A, "KeyC")] // where the device confirms
    [InlineData("monster-ball", ControllerButton.Left, "KeyZ")] // the profile's own place
    public void ButtonsAreWhereOneExpectsThem(string profile, ControllerButton button, string code)
    {
        HandheldControls device = Profiles.Catalog().Profiles.Single(item => item.Id == profile);

        Assert.Equal(code, ControllerMap.For(device).Codes[button]);
    }

    [Fact]
    public async Task AControlStaysHeldUntilTheKeyAndTheControllerLetGo()
    {
        EmulatorClient client = await OpenAsync("behero");
        int left = KeyboardMap.FirstDirection;
        _host.Inputs.Clear();

        client.OnController(Holding(ControllerButton.Left));
        client.OnKey("ArrowLeft", true, false);
        client.OnController(new ControllerState(0, LeftX: -1));
        client.OnController(default);
        Assert.Equal([(left, true)], _host.Inputs);

        client.OnKey("ArrowLeft", false, false);
        Assert.Equal([(left, true), (left, false)], _host.Inputs);
    }

    [Fact]
    public async Task AStickHeldNearItsLimitDoesNotFlutter()
    {
        EmulatorClient client = await OpenAsync("behero");
        int right = KeyboardMap.FirstDirection + 1;
        _host.Inputs.Clear();

        foreach (double x in new[] { 0.3, 0.45, 0.6, 0.45, 0.4, 0.5, 0.2, 0.4 })
        {
            client.OnController(new ControllerState(0, LeftX: x));
        }

        Assert.Equal([(right, true), (right, false)], _host.Inputs);
    }

    [Fact]
    public async Task TheDirectionPadPullsASteeringWheelButTheStickOnlySteers()
    {
        EmulatorClient client = await OpenAsync("bikini-bottom-500");
        int left = KeyboardMap.FirstDirection;
        _host.Inputs.Clear();
        _host.Commands.Clear();

        client.OnController(new ControllerState(0, LeftX: -0.8, LeftY: 0.8));
        Assert.Equal([(left, true)], _host.Inputs);
        Assert.Empty(_host.Commands);

        client.OnController(Holding(ControllerButton.Left, ControllerButton.Down));
        Assert.Equal([(left, true)], _host.Inputs);
        Assert.Equal([new(InputActions.MotionShake)], _host.Commands);
    }

    [Fact]
    public async Task TheRightStickSwingsASwordOncePerPush()
    {
        EmulatorClient client = await OpenAsync("power-rangers-force-in-time");
        _host.Inputs.Clear();
        _host.Commands.Clear();

        // A push is rarely straight, never stops dead, and may cross the middle between two readings.
        foreach ((double x, double y) in new[] { (-0.4, 0.1), (-0.9, 0.6), (-0.6, 0.8), (0.9, 0.1), (0, 0), (0.1, -0.9), (0.2, 0.9) })
        {
            client.OnController(new ControllerState(0, RightX: x, RightY: y));
        }
        Assert.Equal([new(InputActions.MotionSwing, 0), new(InputActions.MotionSwing, 1), new(InputActions.MotionSwing, 2), new(InputActions.MotionSwing, 3)],
            _host.Commands);
        Assert.Empty(_host.Inputs);

        client.OnController(Holding(ControllerButton.RightShoulder));
        client.OnController(default);
        Assert.Equal([(KeyboardMap.MotionHold, true), (KeyboardMap.MotionHold, false)], _host.Inputs);
    }

    [Fact]
    public async Task TheRightStickRubsTheTouchpad()
    {
        EmulatorClient client = await OpenAsync("punirunes");
        _host.Inputs.Clear();

        client.OnController(new ControllerState(0, RightY: -1));
        Assert.Contains((KeyboardMap.FingerContact, true), _host.Inputs);
        Assert.Contains((KeyboardMap.FirstDirection + 2, true), _host.Inputs);

        client.OnController(default);
        Assert.Contains((KeyboardMap.FingerContact, false), _host.Inputs);
    }

    [Fact]
    public async Task StartPausesOncePerPressAndTheTriggerStepsThroughTheSwords()
    {
        EmulatorClient client = await OpenAsync("kenshi-no-michi");

        client.OnController(Holding(ControllerButton.Start));
        client.OnController(Holding(ControllerButton.Start, ControllerButton.A));
        Assert.True(client.Paused);
        client.OnController(default);
        client.OnController(Holding(ControllerButton.Start));
        Assert.False(client.Paused);

        Assert.NotNull(client.Controls);
        Assert.NotNull(client.Controls.Sword);
        int swords = client.Controls.Sword.Identities.Length;
        for (int sword = 1; sword <= swords; sword++)
        {
            Assert.Equal(sword, client.Sword);
            client.OnController(Holding(ControllerButton.RightTrigger));
            client.OnController(default);
        }
        Assert.Equal(1, client.Sword);
    }

    [Fact]
    public async Task AControllerDoesNotPlayBehindADialog()
    {
        EmulatorClient client = await OpenAsync("behero");
        bool open = false;
        client.DialogOpen = () => open;
        client.OnController(Holding(ControllerButton.A));
        _host.Inputs.Clear();

        open = true;
        client.OnController(Holding(ControllerButton.A, ControllerButton.Down));
        Assert.Equal([(0, false)], _host.Inputs);
        client.OnController(Holding(ControllerButton.Start));
        Assert.False(client.Paused);

        open = false;
        client.OnController(Holding(ControllerButton.Down));
        Assert.Equal((KeyboardMap.FirstDirection + 3, true), _host.Inputs[^1]);
    }

    [Fact]
    public async Task OpeningADialogLetsGoUntilTheButtonIsPressedAnew()
    {
        EmulatorClient client = await OpenAsync("behero");
        bool open = false;
        client.DialogOpen = () => open;
        client.OnController(Holding(ControllerButton.A));
        _host.Inputs.Clear();

        open = true;
        client.ReleaseController();
        Assert.Equal([(0, false)], _host.Inputs);
        client.OnController(Holding(ControllerButton.A, ControllerButton.B));
        open = false;
        client.OnController(Holding(ControllerButton.A, ControllerButton.B, ControllerButton.Y));
        Assert.Equal([(0, false), (2, true)], _host.Inputs);

        client.OnController(default);
        client.OnController(Holding(ControllerButton.A));
        Assert.Equal((0, true), _host.Inputs[^1]);
    }

    [Fact]
    public async Task AButtonLetGoForThePlayerLeavesTheStickWithTheSameKeyFree()
    {
        EmulatorClient client = await OpenAsync("punirunes");
        int holdingY = Holding(ControllerButton.Y).Buttons;
        client.OnController(new ControllerState(holdingY));
        client.ReleaseController();
        client.OnController(new ControllerState(holdingY));
        _host.Inputs.Clear();

        client.OnController(new ControllerState(holdingY, RightX: 1));
        Assert.Contains((KeyboardMap.FingerContact, true), _host.Inputs);
        client.OnController(new ControllerState(0, RightX: 1));
        Assert.DoesNotContain((KeyboardMap.FingerContact, false), _host.Inputs);
        client.OnController(default);
        Assert.Contains((KeyboardMap.FingerContact, false), _host.Inputs);
    }

    [Fact]
    public async Task TurningTheDeviceOverLeavesTheKeysFreeAndTurnsOnce()
    {
        EmulatorClient client = await OpenAsync("punirunes-punistarz");
        client.OnController(Holding(ControllerButton.Y));
        client.OnController(Holding(ControllerButton.Y, ControllerButton.Select));
        Assert.True(client.Flipped);
        client.OnController(new ControllerState(Holding(ControllerButton.Y, ControllerButton.Select).Buttons, LeftX: 0.1));
        Assert.True(client.Flipped);
        _host.Inputs.Clear();

        client.OnKey("KeyV", true, false);
        Assert.Equal([(KeyboardMap.FingerContact, true)], _host.Inputs);
        client.OnController(default);
        Assert.Equal([(KeyboardMap.FingerContact, true)], _host.Inputs);
        client.OnKey("KeyV", false, false);
        Assert.Equal((KeyboardMap.FingerContact, false), _host.Inputs[^1]);
    }

    [Fact]
    public void AButtonWhosePlaceIsTakenGetsAnother()
    {
        var signal = new InputSignal { Port = "F", Bit = 1, ActiveLow = true };
        var profile = new DeviceProfile
        {
            Id = "row", Name = "Row",
            Buttons = new() { ["A"] = [signal], ["B"] = [signal], ["C"] = [signal] },
            Controller = new() { ["C"] = ControllerButton.X }
        };

        var map = ControllerMap.For(new HandheldControls(profile, ChipFamily.Gpl951xx));

        Assert.Equal("KeyC", map.Codes[ControllerButton.X]);
        Assert.Equal("KeyX", map.Codes[ControllerButton.A]);
        Assert.Equal("KeyZ", map.Codes[ControllerButton.B]);
    }

    [Fact]
    public async Task TakingTheControllerAwayLetsGo()
    {
        EmulatorClient client = await OpenAsync("behero");
        client.OnControllerConnected(true);
        client.OnController(Holding(ControllerButton.Down));
        _host.Inputs.Clear();

        client.OnControllerConnected(false);

        Assert.Equal([(KeyboardMap.FirstDirection + 3, false)], _host.Inputs);
        Assert.False(client.ControllerConnected);
    }
}
