// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia.Controls;
using Avalonia.Layout;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Player;

/// <summary>
/// The panel that picks a card for the device's barcode reader by its properties and swipes
/// it. Swiping closes the panel, so that the game's answer is in view; the choice stays.
/// </summary>
internal sealed class BarcodeCards
{
    private readonly BarcodeReaderProfile _reader;
    private readonly int[] _options;
    private readonly TextBlock _title = new();
    private readonly TextBlock _action = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Flyout _panel;

    /// <summary>The cards of <paramref name="reader"/>, calling <paramref name="swipe"/> with a card's number.</summary>
    public BarcodeCards(BarcodeReaderProfile reader, Action<int> swipe)
    {
        _reader = reader;
        _options = new int[reader.Fields.Length];
        var button = new Button
        {
            Classes = { "action", "primary" },
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Content = _action
        };
        _panel = ControlPanel.Create(_title, Fields(), button);
        button.Click += (_, _) =>
        {
            _panel.Hide();
            swipe(reader.CardNumber(_options));
        };
        ShowChoice();
    }

    /// <summary>Open the panel at a control.</summary>
    public void Open(Control anchor) => _panel.ShowAt(anchor);

    // Properties with two options share a line; the others have their own.
    private Grid Fields()
    {
        var fields = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 14, RowSpacing = 10 };
        int row = -1;
        int column = 1;
        for (int index = 0; index < _reader.Fields.Length; index++)
        {
            bool half = _reader.Fields[index].Options.Length <= 2;
            column = half && column == 0 ? 1 : 0;
            if (column == 0)
            {
                row++;
                fields.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            }
            Control field = Field(index);
            Grid.SetRow(field, row);
            Grid.SetColumn(field, column);
            Grid.SetColumnSpan(field, half ? 1 : 2);
            fields.Children.Add(field);
            if (!half)
            {
                column = 1;
            }
        }
        return fields;
    }

    private StackPanel Field(int index)
    {
        BarcodeField field = _reader.Fields[index];
        ListBox options = ControlPanel.Tiles(Math.Min(3, field.Options.Length),
            field.Options.Select(option => new TextBlock { Text = option }), 0);
        options.SelectionChanged += (_, _) =>
        {
            _options[index] = Math.Max(0, options.SelectedIndex);
            ShowChoice();
        };
        return new StackPanel
        {
            Spacing = 5,
            Children = { new TextBlock { Classes = { "slot-detail" }, Text = field.Name }, options }
        };
    }

    // Named properties identify a card at a glance; numbered ones need their label.
    private void ShowChoice()
    {
        _title.Text = string.Join(" · ", _reader.Fields.Zip(_options, (field, option) =>
            char.IsDigit(field.Options[option][0]) ? $"{field.Name} {field.Options[option]}" : field.Options[option]));
        _action.Text = $"Swipe {_reader.Name.ToLowerInvariant()} {_reader.CardNumber(_options)}";
    }
}
