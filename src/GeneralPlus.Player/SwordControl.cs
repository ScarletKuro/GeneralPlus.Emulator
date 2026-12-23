// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

/// <summary>The swords to choose from, and the chosen one at the device's side, dragged in and out.</summary>
internal sealed class SwordControl : StackPanel
{
    private readonly SwordProfile _profile;
    private readonly ListBox _swords;
    private readonly SwordSlider _slider;
    private EmulatorClient? _client;

    /// <summary>The control for <paramref name="profile"/>'s swords.</summary>
    public SwordControl(SwordProfile profile)
    {
        _profile = profile;
        Spacing = 8;
        _swords = ControlPanel.Choices([.. profile.Identities.Select((identity, index) => Tile(identity, index + 1))],
            index => _client?.SelectSword(index + 1));
        _swords.Classes.Add("sticks");
        AutomationProperties.SetName(_swords, "Sword");
        _slider = new SwordSlider(profile.Identities[0], profile.MaximumDepth, (depth, settled) => _client?.MoveSword(depth, settled));
        AutomationProperties.SetName(_slider, "Sword depth");
        ToolTip.SetTip(_slider, "Drag the sword in and out");
        Children.AddRange([_swords, _slider]);
    }

    /// <summary>Show the chosen sword and its depth.</summary>
    public void Show(EmulatorClient client)
    {
        _client = client;
        _slider.Show(_profile.Identities[client.Sword - 1], client.SwordDepth);
        _swords.SelectedIndex = client.Sword - 1;
    }

    private static StackPanel Tile(SwordIdentity sword, int number)
    {
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Spacing = 7,
            Children =
            {
                new SwordMark(sword),
                new TextBlock { Text = sword.Name, FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Classes = { "key" }, Text = $"{number}", VerticalAlignment = VerticalAlignment.Center }
            }
        };
    }
}
