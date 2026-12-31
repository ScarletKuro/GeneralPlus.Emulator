// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Player;

/// <summary>
/// Finds a card for the device's barcode reader by name, number, kind or age. The sets take the
/// whole height under the filters, with the cards of the chosen one beside them.
/// </summary>
internal sealed class BarcodeCards : Grid
{
    private const int Columns = 2;
    private readonly BarcodeReaderProfile _reader;
    private readonly Action<int> _swipeCard;
    private readonly TextBox _search = new() { PlaceholderText = "Name or number" };
    private readonly ComboBox _age = new() { SelectedIndex = 0 };
    private readonly ContentControl _sets = new();
    private readonly ContentControl _pieces = new();
    private readonly TextBlock _name = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _number = new() { Classes = { "slot-detail" } };
    private readonly TextBlock _adds = Detail();
    private readonly TextBlock _setAdds = Detail();
    private readonly TextBlock _swipe = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _state = new() { FontSize = 11 };
    private readonly Button _swipeButton;
    private readonly BarcodeSelection _choice;

    /// <summary>The cards of <paramref name="reader"/>, passing the number of a card to swipe to <paramref name="swipe"/>.</summary>
    public BarcodeCards(BarcodeReaderProfile reader, Action<int> swipe)
    {
        _reader = reader;
        _swipeCard = swipe;
        _choice = new BarcodeSelection(reader);
        _search.TextChanged += (_, _) => Filter(() => _choice.Search = _search.Text ?? "");
        RowDefinitions = new RowDefinitions("Auto,*");
        ColumnDefinitions = new ColumnDefinitions("*,232");
        RowSpacing = 12;
        ColumnSpacing = 12;
        _swipeButton = new Button
        {
            Classes = { "action", "primary", "explained" },
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Content = new StackPanel { Children = { _swipe, _state } }
        };
        _swipeButton.Click += (_, _) => _swipeCard(_choice.Card.Number);
        ReaderOn = false;
        StackPanel filters = Filters();
        SetColumnSpan(filters, 2);
        var sets = new ScrollViewer { Content = _sets, Padding = new Thickness(0, 0, 10, 0) };
        SetRow(sets, 1);
        var choice = new ScrollViewer { Content = Choice() };
        SetRow(choice, 1);
        SetColumn(choice, 1);
        Children.AddRange([filters, sets, choice]);
        ShowSets();
        ShowSet();
    }

    /// <summary>The reader whose cards these are.</summary>
    public BarcodeReaderProfile Reader => _reader;

    /// <summary>Whether the game reads a card now; the button says so and works only then.</summary>
    public bool ReaderOn
    {
        get => _swipeButton.IsEnabled;
        set
        {
            _swipeButton.IsEnabled = value;
            _state.Text = value ? "● Reader on" : "○ Reader off";
        }
    }

    /// <summary>Move the keyboard to the search.</summary>
    public void FocusSearch() => _search.Focus();

    // The filters stay in view while the sets scroll.
    private StackPanel Filters()
    {
        string[] ages = [.. _reader.Ages];
        _age.ItemsSource = ages.Prepend("All ages");
        _age.SelectedIndex = 0;
        _age.IsVisible = ages.Length > 1;
        _age.SelectionChanged += (_, _) => Filter(() => _choice.Age = _age.SelectedIndex > 0 ? ages[_age.SelectedIndex - 1] : null);
        ListBox kinds = ControlPanel.Choices([.. _reader.Kinds.Select(kind => kind.Name).Prepend("All").Select(kind => new TextBlock { Text = kind })], index =>
            Filter(() => _choice.Kind = index > 0 ? _reader.Kinds[index - 1].Name : null));
        kinds.ItemsPanel = new FuncTemplate<Panel?>(() => new WrapPanel { ItemSpacing = 6, LineSpacing = 6 });
        kinds.Classes.Add("kinds");
        Grid.SetColumn(_age, 1);
        var first = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8, Children = { _search, _age } };
        return new StackPanel { Spacing = 8, Children = { first, kinds } };
    }

    private static TextBlock Detail()
    {
        return new TextBlock { Classes = { "slot-detail" }, TextWrapping = TextWrapping.Wrap };
    }

    // A filter can move the choice to a card it leaves.
    private void Filter(Action change)
    {
        change();
        ShowSets();
        ShowSet();
    }

    private StackPanel Choice()
    {
        TextBlock note = Detail();
        note.Text = _reader.Note;
        note.IsVisible = _reader.Note.Length != 0;
        var details = new StackPanel { Spacing = 5, Children = { _name, _number, _adds, _setAdds, note } };
        return new StackPanel { Spacing = 10, Children = { _pieces, details, _swipeButton } };
    }

    private void ShowSets()
    {
        BarcodeSetProfile[] sets = [.. _choice.Found];
        if (sets.Length == 0)
        {
            _sets.Content = new TextBlock { Classes = { "slot-detail" }, Text = "No card matches." };
            return;
        }
        ListBox list = ControlPanel.Tiles(Columns, sets.Select(SetTile), Array.IndexOf(sets, _choice.Set));
        foreach (ListBoxItem item in list.Items.OfType<ListBoxItem>())
        {
            item.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        }
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedIndex >= 0)
            {
                _choice.Choose(sets[list.SelectedIndex]);
                ShowSet();
            }
        };
        list.VerticalAlignment = VerticalAlignment.Top;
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
            ColumnDefinitions = new ColumnDefinitions("4,*"),
            ColumnSpacing = 8,
            Children =
            {
                new Border { CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.Parse(_reader.KindOf(set).Color)) },
                names
            }
        };
    }

    private void ShowSet()
    {
        BarcodeSetProfile set = _choice.Set;
        string whole = _reader.DescribeSet(set);
        _setAdds.Text = $"Full set of {_reader.Items.Length}: {whole}";
        _setAdds.IsVisible = whole.Length != 0;
        ShowCard();
        _pieces.IsVisible = _reader.Items.Length != 0;
        if (!_pieces.IsVisible)
        {
            return;
        }
        ListBox pieces = ControlPanel.Tiles(Math.Min(2, set.Cards.Length), set.Cards.Select(PieceTile), _choice.Item);
        pieces.SelectionChanged += (_, _) =>
        {
            _choice.Item = Math.Max(0, pieces.SelectedIndex);
            ShowCard();
        };
        _pieces.Content = pieces;
    }

    private StackPanel PieceTile(BarcodeCardProfile card, int item)
    {
        var tile = new StackPanel
        {
            Width = 90,
            Children =
            {
                new TextBlock { Text = card.Name, HorizontalAlignment = HorizontalAlignment.Center },
                new TextBlock { Classes = { "slot-detail" }, Text = card.StatLine, HorizontalAlignment = HorizontalAlignment.Center }
            }
        };
        ToolTip.SetTip(tile, $"{_reader.Items[item]}: {_choice.Set.FullName(card)}");
        return tile;
    }

    private void ShowCard()
    {
        _name.Text = _choice.CardName;
        _number.Text = $"No. {_choice.Card.Number}";
        _adds.Text = _reader.DescribeCard(_choice.Set, _choice.Card);
        _adds.IsVisible = _adds.Text.Length != 0;
        _swipe.Text = $"Swipe {_choice.CardName}";
    }
}
