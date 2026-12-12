// SPDX-License-Identifier: GPL-2.0-or-later
using Xunit;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Interface.Tests;

public sealed class EmulatorClientTests
{
    private readonly FakeEmulatorHost _host = new();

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
    public async Task OpeningAnotherGameReleasesHeldInputs()
    {
        EmulatorClient client = await OpenedAsync();
        client.SetInput(0, true);

        await client.OpenAsync([5, 6, 7, 8], Profiles.Catalog());

        Assert.Equal([(0, true), (0, false)], _host.Inputs);
    }

    [Fact]
    public async Task TheGameKeysAreTheOnesTheControlsUse()
    {
        EmulatorClient client = await OpenedAsync();
        Assert.NotNull(client.Controls);

        string[] keys = KeyboardMap.GameKeys(client.Controls);

        Assert.All(keys, code => Assert.True(KeyboardMap.InputFor(code, client.Controls) >= 0));
        Assert.Contains("KeyZ", keys);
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
        var catalog = DeviceProfileCatalog.Load([("board.json", definition)]);
        var client = new EmulatorClient(_host);
        await client.OpenAsync([1, 2, 3], catalog);
        Assert.Contains("KeyB", KeyboardMap.GameKeys(client.Controls!));
        client.OnKey("KeyB", true, false);
        client.OnKey("KeyB", true, true);
        client.SetInput(KeyboardMap.Microphone, true);
        client.OnKey("KeyB", false, false);
        Assert.Equal([(8, true)], _host.Inputs);
        client.SetInput(KeyboardMap.Microphone, false);
        Assert.Equal([(8, true), (8, false)], _host.Inputs);
        client.OnKey("KeyB", true, false);
        await client.OpenAsync([4, 5, 6], catalog);
        Assert.Equal([(8, true), (8, false), (8, true), (8, false)], _host.Inputs);
    }

    private async Task<EmulatorClient> OpenedAsync()
    {
        var client = new EmulatorClient(_host);
        await client.OpenAsync([1, 2, 3, 4], Profiles.Catalog());
        return client;
    }
}
