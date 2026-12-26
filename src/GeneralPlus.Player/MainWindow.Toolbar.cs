// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace GeneralPlus.Player;

// Makes room for the device's name in narrow windows.
internal sealed partial class MainWindow
{
    private (double Width, string? Name, bool Card, bool Link) _toolbarFitted;

    private AccessoryMenu? AccessoryMenu => (More.Flyout as Flyout)?.Content as AccessoryMenu;

    /// <summary>
    /// Shows the toolbar in full, else with the card and link buttons behind one,
    /// else also with the ROM button as an icon: the first that leaves the name whole.
    /// </summary>
    private void FitToolbar()
    {
        double width = ToolbarContent.Bounds.Width;
        var fitted = (width, Player.Subtitle, Player.HasCardSlot, Player.HasLink);
        if (width == 0 || fitted == _toolbarFitted)
        {
            return;
        }
        _toolbarFitted = fitted;
        double available = width - ToolbarContent.ColumnSpacing;
        bool both = Player.HasCardSlot && Player.HasLink;
        ArrangeToolbar(grouped: false, iconOnly: false);
        if (NaturalWidth(Brand) + NaturalWidth(Actions) > available && both)
        {
            ArrangeToolbar(grouped: true, iconOnly: false);
        }
        if (NaturalWidth(Brand) + NaturalWidth(Actions) > available)
        {
            ArrangeToolbar(grouped: both, iconOnly: true);
        }
        // Measured without limits above: lay them out again within the window.
        Brand.InvalidateMeasure();
        Actions.InvalidateMeasure();
        ToolbarContent.InvalidateMeasure();
    }

    private void ArrangeToolbar(bool grouped, bool iconOnly)
    {
        Accessories.IsVisible = !grouped && (Player.HasCardSlot || Player.HasLink);
        More.IsVisible = grouped;
        OpenRomText.IsVisible = !iconOnly;
    }

    private static double NaturalWidth(Control control)
    {
        control.Measure(Size.Infinity);
        return control.DesiredSize.Width;
    }

    private void OnShowLink(object? sender, RoutedEventArgs e)
    {
        More.Flyout?.Hide();
        ReleaseKeys();
        Player.ShowLink();
        LinkSteps.Focus();
    }

    private void ShowCards()
    {
        if (More.IsVisible)
        {
            AccessoryMenu?.ShowCard();
            More.Flyout?.ShowAt(More);
            return;
        }
        Card.Flyout?.ShowAt(Card);
    }
}
