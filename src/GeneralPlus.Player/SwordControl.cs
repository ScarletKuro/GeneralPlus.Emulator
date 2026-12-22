// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia.Automation;
using Avalonia.Controls;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

/// <summary>A sword to push into the device: which one, chosen while it is out, and how deep it is.</summary>
internal sealed class SwordControl : StackPanel
{
    private readonly Action<InputCommand> _send;
    private readonly ListBox _swords;
    private readonly Slider _depth;
    private int _sword = 1;
    private int _shownDepth;

    /// <summary>The control for <paramref name="profile"/>'s swords, sending what the player does.</summary>
    public SwordControl(SwordProfile profile, Action<InputCommand> send)
    {
        _send = send;
        Width = 270;
        Spacing = 6;
        _swords = ControlPanel.Choices(profile.Identities.Length, profile.Identities.Select(identity => identity.Name), Choose);
        AutomationProperties.SetName(_swords, "Sword");
        // The keys that play the game stay with it, so the slider takes the pointer only.
        _depth = new Slider { Maximum = profile.MaximumDepth, IsSnapToTickEnabled = true, TickFrequency = 1, Focusable = false };
        AutomationProperties.SetName(_depth, "Sword depth");
        ToolTip.SetTip(_depth, "Drag to push the sword in (↑ ↓)");
        _depth.ValueChanged += (_, _) => Move((int)_depth.Value);
        var pushedIn = new TextBlock { Classes = { "slot-detail" }, Text = "In" };
        Grid.SetColumn(pushedIn, 1);
        var ends = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Children = { new TextBlock { Classes = { "slot-detail" }, Text = "Out" }, pushedIn }
        };
        Children.AddRange([_swords, _depth, ends]);
    }

    /// <summary>Show the chosen sword and its depth.</summary>
    public void Show(EmulatorClient client)
    {
        _sword = client.Sword;
        _shownDepth = client.SwordDepth;
        _swords.SelectedIndex = _sword - 1;
        _swords.IsEnabled = _shownDepth == 0;
        _depth.Value = _shownDepth;
    }

    private void Choose(int index)
    {
        if (index >= 0 && index + 1 != _sword)
        {
            _send(new InputCommand(InputActions.SwordSelect, index + 1));
        }
    }

    private void Move(int depth)
    {
        if (depth != _shownDepth)
        {
            _send(new InputCommand(InputActions.SwordDepth, depth));
        }
    }
}
