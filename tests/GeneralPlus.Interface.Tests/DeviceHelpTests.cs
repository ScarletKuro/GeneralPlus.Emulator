// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Hosting;
using Xunit;

namespace GeneralPlus.Interface.Tests;

/// <summary>The help dialog's contents for the repository's profiles.</summary>
public sealed class DeviceHelpTests
{
    [Fact]
    public void EveryProfilesHelpMatchesItsControlsAndKeys()
    {
        foreach (HandheldControls device in Profiles.Catalog().Profiles)
        {
            DeviceHelp help = DeviceHelp.For(device, canLink: true);

            Assert.Equal(device.Definition.HelpControls().Order(), help.Controls.Select(control => control.Id).Order());
            foreach (HelpControl control in help.Controls)
            {
                Assert.All(control.Keys, key => Assert.True(KeyboardMap.IsGameKey(key, device), $"{device.Id}: {control.Id} {key}"));
                Assert.True(device.Definition.Help.Controls.TryGetValue(control.Id, out string? action) == false
                    || action == control.Action, $"{device.Id}: {control.Id}");
            }
            // Every key the game uses is explained.
            Assert.Equal(KeyboardMap.GameKeys(device).Order(), help.Controls.SelectMany(control => control.Keys).Distinct().Order());
        }
    }

    [Fact]
    public void AFrontendWithoutLinkingSaysSo()
    {
        HandheldControls device = Profiles.Catalog().Profiles.First(profile => profile.Link is not null);

        DeviceHelp browser = DeviceHelp.For(device, canLink: false);

        Assert.DoesNotContain(browser.Controls, control => control.Id == "link");
        Assert.Contains(browser.Missing, text => text.StartsWith("Linking", StringComparison.Ordinal));
    }

    [Fact]
    public void HelpForAControlTheBoardLacksIsRejected()
    {
        var buttons = new Dictionary<string, InputSignal[]> { ["A"] = [new InputSignal { Port = "B", Bit = 0, ActiveLow = true }] };
        var profile = new DeviceProfile
        {
            Id = "board",
            Name = "Board",
            Buttons = buttons,
            Help = new HelpProfile { Controls = new Dictionary<string, string> { ["B"] = "Jump" } },
        };

        InvalidDataException problem = Assert.Throws<InvalidDataException>(() => profile.Validate(ChipFamily.Gpl951xx));

        Assert.Contains("'B'", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AdviceForALinkTheBoardLacksIsRejected()
    {
        var buttons = new Dictionary<string, InputSignal[]> { ["A"] = [new InputSignal { Port = "B", Bit = 0, ActiveLow = true }] };
        var profile = new DeviceProfile
        {
            Id = "board",
            Name = "Board",
            Buttons = buttons,
            Help = new HelpProfile { Linked = "Choose Versus." },
        };

        InvalidDataException problem = Assert.Throws<InvalidDataException>(() => profile.Validate(ChipFamily.Gpl951xx));

        Assert.Contains("no link", problem.Message, StringComparison.Ordinal);
    }
}
