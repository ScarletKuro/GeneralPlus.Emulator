// SPDX-License-Identifier: GPL-2.0-or-later
using Bunit;
using GeneralPlus.Devices;
using GeneralPlus.Interface.Components;
using Xunit;

namespace GeneralPlus.Interface.Tests;

public sealed class TouchControlsTests
{
    [Fact]
    public void MicrophoneHasItsOwnHeldInputAlongsideTheLever()
    {
        using var context = new BunitContext();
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
        var catalog = GeneralPlus.Devices.Profiles.DeviceProfileCatalog.Load([("board.json", definition)]);
        HandheldControls controls = catalog.Resolve([], "auto");
        var view = context.Render<TouchControls>(parameters => parameters.Add(component => component.Controls, controls));
        var microphone = view.Find("button[aria-label='Microphone']");
        Assert.Equal("8", microphone.GetAttribute("data-input"));
        Assert.Equal("KeyB", microphone.GetAttribute("data-key"));
        Assert.NotNull(view.Find("[data-lever]"));
    }

    [Fact]
    public void MicrophoneBadgeIsAnIconSoNoTwoButtonsShowTheSameLetter()
    {
        using var context = new BunitContext();
        // This board has buttons A to D and a microphone on the B key.
        HandheldControls controls = Profiles.Catalog().Resolve([], "monster-ball");
        var view = context.Render<TouchControls>(parameters => parameters.Add(component => component.Controls, controls));

        string[] badges = [.. view.FindAll(".button-id").Select(badge => badge.TextContent.Trim()).Where(text => text.Length != 0)];

        Assert.Equal(badges.Length, badges.Distinct(StringComparer.Ordinal).Count());
        Assert.NotNull(view.Find("button[aria-label='Microphone'] .button-id svg"));
    }

    [Fact]
    public void RotaryControlsOfferContinuousTurningWithoutJoystickRepeat()
    {
        using var context = new BunitContext();
        HandheldControls controls = Profiles.Catalog().Resolve([], "sumikko-gacha");

        var view = context.Render<TouchControls>(parameters => parameters.Add(component => component.Controls, controls));

        Assert.Empty(view.FindAll("[data-joystick], .direction-pad"));
        Assert.Equal("4", view.Find("button[aria-label='Turn left']").GetAttribute("data-input"));
        Assert.Equal("5", view.Find("button[aria-label='Turn right']").GetAttribute("data-input"));
        Assert.Equal(3, view.FindAll(".action-button").Count);
        Assert.NotNull(view.Find("button[aria-label='Confirm / Power']"));
        Assert.NotNull(view.Find("[data-rotary]"));
        Assert.Contains("Your movement sets the speed", view.Markup);
        Assert.Equal(["ArrowLeft", "ArrowRight", "KeyZ", "KeyX", "KeyC"], KeyboardMap.GameKeys(controls));
    }
}
