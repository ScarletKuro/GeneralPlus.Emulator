// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace GeneralPlus.Player;

/// <summary>Inserts, chooses and ejects the device's card.</summary>
internal sealed partial class CardPanel : UserControl
{
    public CardPanel()
    {
        InitializeComponent();
    }

    /// <summary>A card file is to be chosen, which the window does.</summary>
    public event EventHandler<RoutedEventArgs>? InsertRequested;

    private void OnInsert(object? sender, RoutedEventArgs e) => InsertRequested?.Invoke(this, e);
}
