// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace GeneralPlus.Player;

/// <summary>The card panel and the link dialog behind one toolbar button, for windows without room for two.</summary>
internal sealed partial class AccessoryMenu : UserControl
{
    public AccessoryMenu()
    {
        InitializeComponent();
    }

    /// <inheritdoc cref="CardPanel.InsertRequested"/>
    public event EventHandler<RoutedEventArgs>? InsertRequested;

    /// <summary>The player wants to link.</summary>
    public event EventHandler<RoutedEventArgs>? LinkRequested;

    /// <summary>Go back to the choice between the two.</summary>
    public void ShowChoices()
    {
        Choices.IsVisible = true;
        Chosen.IsVisible = false;
    }

    /// <summary>Show the card panel.</summary>
    public void ShowCard()
    {
        Choices.IsVisible = false;
        Chosen.IsVisible = true;
    }

    private void OnChooseCard(object? sender, RoutedEventArgs e) => ShowCard();

    private void OnChooseLink(object? sender, RoutedEventArgs e) => LinkRequested?.Invoke(this, e);

    private void OnBack(object? sender, RoutedEventArgs e) => ShowChoices();

    private void OnInsert(object? sender, RoutedEventArgs e) => InsertRequested?.Invoke(this, e);
}
