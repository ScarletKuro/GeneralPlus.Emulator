// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

/// <summary>Interchangeable sticks: the chosen one over the device's slot, and the others beside it.</summary>
internal sealed class StickControl : StackPanel
{
    private readonly SelectorProfile _selector;
    private readonly StickSlider _slider;
    private readonly ListBox _sticks;
    private EmulatorClient? _client;

    /// <summary>The sticks of <paramref name="selector"/>, whose first choice is the empty slot.</summary>
    public StickControl(SelectorProfile selector)
    {
        _selector = selector;
        string name = selector.Name.ToLowerInvariant();
        Orientation = Orientation.Horizontal;
        Spacing = 10;
        _slider = new StickSlider(selector.Encoder?.MaximumPosition ?? 1, (depth, settled) => _client?.MoveAccessory(depth, settled));
        AutomationProperties.SetName(_slider, $"{selector.Name} depth");
        ToolTip.SetTip(_slider, $"Choose a {name}, then drag it in and out");
        _sticks = ControlPanel.Tiles(1, selector.Choices.Skip(1).Select((choice, index) => Tile(choice, index + 1)), -1);
        foreach (ListBoxItem item in _sticks.Items.OfType<ListBoxItem>())
        {
            item.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        }
        _sticks.Classes.Add("choices");
        _sticks.Classes.Add("sticks");
        // Choosing the same one again puts it away.
        _sticks.SelectionMode = SelectionMode.Single | SelectionMode.Toggle;
        _sticks.SelectionChanged += (_, _) => Choose(_sticks.SelectedIndex + 1);
        AutomationProperties.SetName(_sticks, selector.Name);
        Children.AddRange([_slider, _sticks]);
    }

    /// <summary>Show the stick <paramref name="client"/> has chosen, and how far it is in.</summary>
    public void Show(EmulatorClient client)
    {
        _client = client;
        int selected = client.SelectedAccessory;
        _slider.Show(selected == 0 ? null : ColorOf(_selector.Choices[selected]), client.AccessoryDepth);
        _sticks.SelectedIndex = selected - 1;
    }

    private void Choose(int index)
    {
        if (_client is { } client && index != client.SelectedAccessory)
        {
            client.SelectAccessory(index);
        }
    }

    private static Grid Tile(SelectorChoice choice, int number)
    {
        var color = new SolidColorBrush(ColorOf(choice));
        var mark = new Panel
        {
            Width = 14,
            Height = 26,
            Children =
            {
                new Border { Background = color, Width = 6, Height = 18, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Bottom },
                new Border { Background = color, Width = 14, Height = 14, CornerRadius = new CornerRadius(7), VerticalAlignment = VerticalAlignment.Top }
            }
        };
        var name = new TextBlock { Text = choice.Name, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(name, 1);
        var key = new TextBlock { Classes = { "key" }, Text = $"{number}", VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(key, 2);
        return new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            ColumnSpacing = 8,
            Children = { mark, name, key }
        };
    }

    // Sticks without a colour of their own use the interface's accent.
    private static Color ColorOf(SelectorChoice choice)
    {
        return Color.Parse(choice.Color ?? "#A7C3FF");
    }
}
