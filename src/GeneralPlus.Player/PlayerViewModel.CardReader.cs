// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Player;

// The dialog that finds a card for the device's barcode reader.
internal sealed partial class PlayerViewModel
{
    private bool _cardsOpen;

    /// <summary>Whether the card dialog is open.</summary>
    public bool CardsOpen => _cardsOpen;

    /// <summary>Choose a card and hold the game meanwhile.</summary>
    public void ShowCards()
    {
        if (Playing && !DialogOpen)
        {
            _cardsOpen = true;
            HoldGame();
        }
    }

    /// <summary>Close the dialog, so that the game's answer is in view, and swipe a card.</summary>
    public void SwipeCard(int number)
    {
        CloseDialog();
        Client.Send(new InputCommand(InputActions.BarcodeSwipe, number));
    }
}
