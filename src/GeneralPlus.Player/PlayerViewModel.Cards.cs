// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

// The device's card slot and the player's cards.
internal sealed partial class PlayerViewModel
{
    private bool _cardBusy;
    private string? _cardError;

    /// <summary>Whether the open device takes cards.</summary>
    public bool HasCardSlot => Client.Controls?.CardSlot is not null;

    /// <summary>What the device calls its card slot.</summary>
    public string? CardSlotName => Client.Controls?.CardSlot?.Name;

    /// <summary>The inserted card.</summary>
    public string InsertedCardName => Client.Cards.InsertedName ?? "No card inserted";

    /// <summary>Whether a card is in the slot.</summary>
    public bool CardInserted => Client.Cards.InsertedHash is not null;

    /// <summary>What choosing a card file does.</summary>
    public string InsertCardText => CardInserted ? "Replace…" : "Insert card…";

    /// <summary>The cards used before.</summary>
    public CardInfo[] SavedCards => Client.Cards.Cards;

    /// <summary>Whether there are cards to choose from.</summary>
    public bool HasSavedCards => SavedCards.Length > 0;

    /// <summary>Whether the card slot can be used now.</summary>
    public bool CardReady => !_cardBusy;

    /// <summary>Why the last card action failed.</summary>
    public string? CardError => _cardError;

    /// <summary>The inserted card among the saved ones; choosing another inserts it.</summary>
    public CardInfo? SelectedCard
    {
        get => Array.Find(SavedCards, card => card.Hash == Client.Cards.InsertedHash);
        set
        {
            // The list clears its selection while its entries are replaced.
            if (value is not null && value.Hash != Client.Cards.InsertedHash)
            {
                _ = RunCardAsync(new CardCommand(CardOperation.Insert, Hash: value.Hash));
            }
        }
    }

    /// <summary>Take the card out.</summary>
    public Task EjectCardAsync() => RunCardAsync(new CardCommand(CardOperation.Eject));

    /// <summary>Put in a card from an image, which joins the saved cards.</summary>
    public Task InsertCardAsync(string name, byte[] image)
    {
        return RunCardAsync(new CardCommand(CardOperation.Import, name, Image: image));
    }

    private async Task RunCardAsync(CardCommand command)
    {
        if (_cardBusy)
        {
            return;
        }
        _cardBusy = true;
        _cardError = null;
        Refresh();
        try
        {
            await Client.CardAsync(command);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or ArgumentException or EmulatorHostException)
        {
            _cardError = exception.Message;
        }
        _cardBusy = false;
        Refresh();
    }
}
