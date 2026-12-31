// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Player;

/// <summary>
/// A slot for an accessory with several identities, such as a jewel: it shows what is set,
/// and its panel offers every accessory.
/// </summary>
internal sealed class AccessorySlot : Button
{
    private const int Columns = 3;
    private readonly SelectorProfile _selector;
    private readonly Action<int> _select;
    private readonly AccessoryShape _picture;
    private readonly TextBlock _name = new() { Classes = { "slot-choice" } };
    private readonly TextBlock _detail = new() { Classes = { "slot-detail" } };
    private readonly ListBox _tiles;
    private readonly Button _remove;
    private int _shown = -1;

    /// <summary>A slot for <paramref name="selector"/>, calling <paramref name="select"/> with a choice.</summary>
    public AccessorySlot(SelectorProfile selector, Action<int> select)
    {
        _selector = selector;
        _select = select;
        _picture = new AccessoryShape { Width = 34, Height = 34 };
        Classes.Add("slot");
        // The first choice is the empty slot, which the button below the tiles restores.
        _tiles = ControlPanel.Tiles(Columns, selector.Choices.Skip(1).Select(choice => Tile(choice, selector.ShapeOf(choice))), -1);
        _tiles.SelectionMode = SelectionMode.Single;
        _tiles.SelectionChanged += (_, _) => Choose(_tiles.SelectedIndex + 1);
        _remove = new Button { Classes = { "action" }, Content = $"Remove {selector.Name}" };
        _remove.Click += (_, _) => Choose(0);
        Flyout = ControlPanel.Create(new TextBlock { Text = selector.Name }, _tiles, _remove);
        var text = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { new TextBlock { Classes = { "slot-detail" }, Text = selector.Name }, _name, _detail }
        };
        Grid.SetColumn(text, 1);
        Content = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            ColumnSpacing = 10,
            Children = { _picture, text }
        };
        Show(0);
    }

    /// <inheritdoc/>
    protected override Type StyleKeyOverride => typeof(Button);

    /// <summary>Show which accessory is set.</summary>
    public void Show(int selected)
    {
        if (selected == _shown)
        {
            return;
        }
        _shown = selected;
        SelectorChoice choice = _selector.Choices[selected];
        _picture.Show(_selector.ShapeOf(choice), choice.Color, empty: selected == 0);
        _name.Text = selected == 0 ? "None set" : choice.Name;
        _detail.Text = choice.Detail;
        _detail.IsVisible = selected != 0 && choice.Detail is not null;
        _tiles.SelectedIndex = selected - 1;
        _remove.IsEnabled = selected != 0;
        AutomationProperties.SetName(this, $"{_selector.Name}: {_name.Text}. Change");
        ToolTip.SetTip(this, $"Change {_selector.Name}");
    }

    private void Choose(int index)
    {
        if (index != _shown)
        {
            _select(index);
        }
    }

    private static StackPanel Tile(SelectorChoice choice, string shape)
    {
        var picture = new AccessoryShape { Width = 40, Height = 40 };
        picture.Show(shape, choice.Color, empty: false);
        var tile = new StackPanel
        {
            Spacing = 4,
            Children = { picture, new TextBlock { Text = choice.Name, FontWeight = FontWeight.SemiBold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap } }
        };
        if (choice.Detail is { } detail)
        {
            tile.Children.Add(new TextBlock { Classes = { "slot-detail" }, Text = detail, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
        }
        return tile;
    }
}
