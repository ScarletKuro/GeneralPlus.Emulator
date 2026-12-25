// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Player;

/// <summary>
/// The panel that finds a set of cards for the device's barcode reader by name, kind or age and
/// swipes one of its cards. Swiping closes the panel, so that the game's answer
/// is in view; the choice stays.
/// </summary>
internal sealed class BarcodeCards
{
    private const int Columns = 2;
    private readonly BarcodeReaderProfile _reader;
    private readonly Action<InputCommand> _send;
    private readonly TextBox _search = new() { PlaceholderText = "Search cards" };
    private readonly ComboBox _age = new() { SelectedIndex = 0 };
    private readonly ContentControl _sets = new();
    private readonly ContentControl _pieces = new();
    private readonly TextBlock _name = new() { FontWeight = FontWeight.SemiBold };
    private readonly TextBlock _summary = new()
    {
        Classes = { "slot-detail" }, TextWrapping = TextWrapping.Wrap, MaxWidth = 380, HorizontalAlignment = HorizontalAlignment.Left
    };
    private readonly Flyout _panel;
    private BarcodeSetProfile _set;
    private int _item;
    private string? _kind;

    /// <summary>The cards of <paramref name="reader"/>, passing the action that swipes the choice to <paramref name="send"/>.</summary>
    public BarcodeCards(BarcodeReaderProfile reader, Action<InputCommand> send)
    {
        _reader = reader;
        _send = send;
        _set = reader.Sets[0];
        _search.TextChanged += (_, _) => ShowSets();
        _panel = ControlPanel.Create(new TextBlock { Text = $"Choose a {reader.Name.ToLowerInvariant()}" }, _sets, Choice(), Filters());
        ShowSets();
        ShowChoice();
    }

    /// <summary>Open the panel at a control.</summary>
    public void Open(Control anchor) => _panel.ShowAt(anchor);

    // The filters stay in view while the sets scroll.
    private StackPanel Filters()
    {
        string[] ages = [.. _reader.Ages];
        _age.ItemsSource = ages.Prepend("All ages");
        _age.SelectedIndex = 0;
        _age.IsVisible = ages.Length > 1;
        _age.SelectionChanged += (_, _) => ShowSets();
        ListBox kinds = ControlPanel.Choices([.. _reader.Kinds.Select(kind => kind.Name).Prepend("All").Select(kind => new TextBlock { Text = kind })], index =>
        {
            _kind = index > 0 ? _reader.Kinds[index - 1].Name : null;
            ShowSets();
        });
        kinds.ItemsPanel = new FuncTemplate<Panel?>(() => new WrapPanel { ItemSpacing = 6, LineSpacing = 6 });
        kinds.Classes.Add("kinds");
        kinds.MaxWidth = 360;
        Grid.SetColumn(_age, 1);
        var first = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8, Children = { _search, _age } };
        return new StackPanel { Spacing = 8, Children = { first, kinds } };
    }

    private StackPanel Choice()
    {
        var swipe = new Button
        {
            Classes = { "action", "primary" },
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Content = new TextBlock { Text = $"Swipe {_reader.Name.ToLowerInvariant()}", VerticalAlignment = VerticalAlignment.Center }
        };
        swipe.Click += (_, _) =>
        {
            _panel.Hide();
            _send(new InputCommand(InputActions.BarcodeSwipe, _set.Cards[_item].Number));
        };
        return new StackPanel { Spacing = 8, Children = { _pieces, _name, _summary, swipe } };
    }

    private void ShowSets()
    {
        IReadOnlyList<BarcodeSetProfile> found = _reader.Find(_search.Text, _kind, _age.SelectedIndex > 0 ? (string?)_age.SelectedItem : null);
        if (found.Count == 0)
        {
            _sets.Content = new TextBlock { Classes = { "slot-detail" }, Text = "No card matches." };
            return;
        }
        BarcodeSetProfile[] sets = [.. found];
        ListBox list = ControlPanel.Tiles(Columns, sets.Select(SetTile), -1);
        // The chosen set may be filtered out.
        list.SelectionMode = SelectionMode.Single;
        list.SelectedIndex = Array.IndexOf(sets, _set);
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedIndex >= 0)
            {
                _set = sets[list.SelectedIndex];
                ShowChoice();
            }
        };
        _sets.Content = list;
    }

    private Grid SetTile(BarcodeSetProfile set)
    {
        var names = new StackPanel
        {
            Children =
            {
                new TextBlock { Text = set.Title, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Classes = { "slot-detail" }, Text = set.Age.Length == 0 ? set.Kind : $"{set.Kind}, {set.Age}" }
            }
        };
        Grid.SetColumn(names, 1);
        return new Grid
        {
            Width = 160,
            ColumnDefinitions = new ColumnDefinitions("4,*"),
            ColumnSpacing = 8,
            Children =
            {
                new Border { CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.Parse(_reader.KindOf(set).Color)) },
                names
            }
        };
    }

    private void ShowChoice()
    {
        ListBox pieces = ControlPanel.Tiles(Math.Min(3, _set.Cards.Length), _set.Cards.Select(PieceTile), _item);
        pieces.SelectionChanged += (_, _) =>
        {
            _item = Math.Max(0, pieces.SelectedIndex);
            ShowName();
        };
        _pieces.Content = pieces;
        _summary.Text = _reader.Describe(_set);
        ShowName();
    }

    private StackPanel PieceTile(BarcodeCardProfile card, int item)
    {
        var tile = new StackPanel
        {
            Width = 100,
            Children =
            {
                new TextBlock { Text = card.Name, HorizontalAlignment = HorizontalAlignment.Center },
                new TextBlock { Classes = { "slot-detail" }, Text = card.StatLine, HorizontalAlignment = HorizontalAlignment.Center }
            }
        };
        ToolTip.SetTip(tile, $"{_reader.Items[item]}: {_set.FullName(card)}");
        return tile;
    }

    private void ShowName()
    {
        _name.Text = _set.FullName(_set.Cards[_item]);
    }
}
