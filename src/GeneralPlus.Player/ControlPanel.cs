// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;

namespace GeneralPlus.Player;

/// <summary>The panels that device controls open above themselves.</summary>
internal static class ControlPanel
{
    /// <summary>A panel with a title, and filters if any, over its content and actions under it.</summary>
    public static Flyout Create(TextBlock title, Control content, Control actions, Control? filters = null)
    {
        title.Classes.Add("panel-title");
        var scroller = new ScrollViewer { Content = content, Padding = new Thickness(0, 0, 10, 0) };
        var heading = new StackPanel { Spacing = 10, Children = { title } };
        if (filters is not null)
        {
            heading.Children.Add(filters);
        }
        Grid.SetRow(scroller, 1);
        Grid.SetRow(actions, 2);
        return new Flyout
        {
            Placement = PlacementMode.Top,
            FlyoutPresenterClasses = { "options", "wide" },
            Content = new Grid
            {
                RowDefinitions = new RowDefinitions("Auto,*,Auto"),
                RowSpacing = 12,
                Margin = new Thickness(8, 0),
                Children = { heading, scroller, actions }
            }
        };
    }

    /// <summary>Choices as tiles in equal columns, of which one is chosen.</summary>
    public static ListBox Tiles(int columns, IEnumerable<Control> tiles, int selected)
    {
        var list = new ListBox
        {
            Classes = { "tiles" },
            ItemsPanel = new Avalonia.Controls.Templates.FuncTemplate<Panel?>(() => new UniformGrid { Columns = columns }),
            SelectionMode = SelectionMode.AlwaysSelected
        };
        foreach (Control tile in tiles)
        {
            list.Items.Add(new ListBoxItem { Content = tile, HorizontalContentAlignment = HorizontalAlignment.Center });
        }
        list.SelectedIndex = selected;
        list.AddHandler(InputElement.KeyDownEvent, (_, e) => e.Handled = Move(list, columns, e.Key), RoutingStrategies.Tunnel);
        return list;
    }

    // The grid of tiles has no keyboard movement of its own. Returns whether the key is one that moves.
    private static bool Move(ListBox list, int columns, Key key)
    {
        int index = list.SelectedIndex;
        int? target = key switch
        {
            Key.Left => index - 1,
            Key.Right => index + 1,
            Key.Up => index - columns,
            Key.Down => index + columns,
            Key.Home => 0,
            Key.End => list.ItemCount - 1,
            _ => null
        };
        if (target >= 0 && target < list.ItemCount)
        {
            list.SelectedIndex = target.Value;
            list.ContainerFromIndex(target.Value)?.Focus(NavigationMethod.Directional);
        }
        return target is not null;
    }

    /// <summary>Small tiles in a row, for a choice among a few that stays in view.</summary>
    public static ListBox Choices(IReadOnlyCollection<Control> tiles, Action<int> choose)
    {
        ListBox list = Tiles(tiles.Count, tiles, 0);
        list.Classes.Add("choices");
        list.SelectionChanged += (_, _) => choose(list.SelectedIndex);
        return list;
    }
}
