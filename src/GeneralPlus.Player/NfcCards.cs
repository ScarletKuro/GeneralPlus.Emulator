// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Player;

/// <summary>
/// The panel that finds a card for the device's NFC reader by name or kind and slashes it.
/// Slashing closes the panel, so that the game's answer is in view; the choice stays.
/// </summary>
internal sealed class NfcCards
{
    private const int Columns = 2;
    // One per kind, in the order the profile introduces them.
    private static readonly IBrush[] KindBrushes =
        [.. new[] { "#5AA9FF", "#FF9D5C", "#5BD6A0", "#B892FF", "#F2CF5B" }.Select(colour => new SolidColorBrush(Color.Parse(colour)))];
    private readonly NfcReaderProfile _reader;
    private readonly string[] _kinds;
    private readonly TextBox _search;
    private readonly StackPanel _cards = new() { Spacing = 6 };
    private readonly TextBlock _action = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly List<ListBox> _lists = [];
    private readonly Flyout _panel;
    private NfcCardProfile _chosen;
    private string? _kind;
    private bool _choosing;

    /// <summary>The cards of <paramref name="reader"/>, calling <paramref name="slash"/> with a card's number.</summary>
    public NfcCards(NfcReaderProfile reader, Action<int> slash)
    {
        _reader = reader;
        _kinds = [.. reader.Kinds];
        _chosen = reader.Find(null, null)[0];
        _search = new TextBox { PlaceholderText = $"Search {reader.Cards.Length} cards" };
        _search.TextChanged += (_, _) => ShowCards();
        ListBox kinds = ControlPanel.Choices([.. _kinds.Prepend("All").Select(kind => new TextBlock { Text = kind })], index =>
        {
            _kind = index > 0 ? _kinds[index - 1] : null;
            ShowCards();
        });
        // Each as wide as its name, on a second line if need be.
        kinds.ItemsPanel = new FuncTemplate<Panel?>(() => new WrapPanel { ItemSpacing = 6, LineSpacing = 6 });
        kinds.Classes.Add("kinds");
        var button = new Button
        {
            Classes = { "action", "primary" },
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Content = _action
        };
        // The filters stay in view while the cards scroll.
        var filters = new StackPanel { Spacing = 8, Children = { _search, kinds } };
        _panel = ControlPanel.Create(new TextBlock { Text = $"Choose a {reader.Name.ToLowerInvariant()}" }, _cards, button, filters);
        button.Click += (_, _) =>
        {
            _panel.Hide();
            slash(_chosen.Number);
        };
        ShowCards();
        ShowChoice();
    }

    /// <summary>Open the panel at a control.</summary>
    public void Open(Control anchor) => _panel.ShowAt(anchor);

    private void ShowCards()
    {
        _cards.Children.Clear();
        _lists.Clear();
        IReadOnlyList<NfcCardProfile> found = _reader.Find(_search.Text, _kind);
        foreach (IGrouping<bool, NfcCardProfile> group in found.GroupBy(card => card.Included))
        {
            _cards.Children.Add(new TextBlock { Classes = { "slot-detail" }, Text = group.Key ? "Came with the device" : "Other cards" });
            _cards.Children.Add(Tiles([.. group]));
        }
        if (found.Count == 0)
        {
            _cards.Children.Add(new TextBlock { Classes = { "slot-detail" }, Text = "No card matches." });
        }
    }

    private ListBox Tiles(NfcCardProfile[] cards)
    {
        ListBox list = ControlPanel.Tiles(Columns, cards.Select(Tile), Array.IndexOf(cards, _chosen));
        // The chosen card is in at most one of the groups.
        list.SelectionMode = SelectionMode.Single;
        list.SelectedIndex = Array.IndexOf(cards, _chosen);
        list.SelectionChanged += (_, _) =>
        {
            if (_choosing || list.SelectedIndex < 0)
            {
                return;
            }
            _choosing = true;
            _chosen = cards[list.SelectedIndex];
            foreach (ListBox other in _lists.Where(other => other != list))
            {
                other.SelectedIndex = -1;
            }
            _choosing = false;
            ShowChoice();
        };
        _lists.Add(list);
        return list;
    }

    private Grid Tile(NfcCardProfile card)
    {
        var names = new StackPanel
        {
            Children =
            {
                new TextBlock { Text = card.Name, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Classes = { "slot-detail" }, Text = card.PrintedName }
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
                new Border { CornerRadius = new CornerRadius(2), Background = KindBrushes[Array.IndexOf(_kinds, card.Kind) % KindBrushes.Length] },
                names
            }
        };
    }

    private void ShowChoice()
    {
        _action.Text = $"Slash {_chosen.Name}";
    }
}
