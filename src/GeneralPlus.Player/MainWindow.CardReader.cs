// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Player;

// The dialog that finds a card for the device's barcode reader.
internal sealed partial class MainWindow
{
    private void ChooseCard(BarcodeReaderProfile reader)
    {
        // The choice stays until the device changes.
        if (CardChoice.Content is not BarcodeCards cards || cards.Reader != reader)
        {
            cards = new BarcodeCards(reader, Player.SwipeCard);
            CardChoice.Content = cards;
        }
        cards.ReaderOn = Player.Client.CardReaderOn;
        ReleaseKeys();
        Player.ShowCards();
        cards.FocusSearch();
    }
}
