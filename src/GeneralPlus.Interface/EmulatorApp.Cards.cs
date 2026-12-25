// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using GeneralPlus.Interface.Components;

namespace GeneralPlus.Interface;

// The cards of a device with a barcode reader.
public partial class EmulatorApp
{
    private bool _cardsOpen;
    private CardDialog? _cards;

    // The game waits while a card is looked for and sees the swipe once it runs again.
    private async Task ShowCardsAsync()
    {
        if (_cardsOpen || _helpOpen || _profilePickerOpen || _confirming || _cards is null || _interface is null)
        {
            return;
        }
        _cardsOpen = true;
        bool paused = Client.Paused;
        Client.SetPaused(true);
        bool swiped = false;
        try
        {
            swiped = await _interface.ShowCardsAsync();
        }
        finally
        {
            Client.SetPaused(paused);
            _cardsOpen = false;
        }
        if (swiped)
        {
            Client.Send(new InputCommand(InputActions.BarcodeSwipe, _cards.CardNumber));
        }
    }
}
