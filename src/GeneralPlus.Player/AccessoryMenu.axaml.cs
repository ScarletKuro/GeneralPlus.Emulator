// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace GeneralPlus.Player;

/// <summary>The card and link panels behind one toolbar button, for windows without room for two.</summary>
internal sealed partial class AccessoryMenu : UserControl
{
    public AccessoryMenu()
    {
        InitializeComponent();
    }

    /// <inheritdoc cref="CardPanel.InsertRequested"/>
    public event EventHandler<RoutedEventArgs>? InsertRequested;

    /// <summary>Go back to the choice between the panels.</summary>
    public void ShowChoices()
    {
        Choices.IsVisible = true;
        Chosen.IsVisible = false;
    }

    /// <summary>Show the card panel.</summary>
    public void ShowCard() => Show(Card);

    private void Show(UserControl panel)
    {
        Card.IsVisible = panel == Card;
        Link.IsVisible = panel == Link;
        Choices.IsVisible = false;
        Chosen.IsVisible = true;
    }

    private void OnChooseCard(object? sender, RoutedEventArgs e) => ShowCard();

    private void OnChooseLink(object? sender, RoutedEventArgs e) => Show(Link);

    private void OnBack(object? sender, RoutedEventArgs e) => ShowChoices();

    private void OnInsert(object? sender, RoutedEventArgs e) => InsertRequested?.Invoke(this, e);
}
