// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Hosting;

public abstract partial class LocalEmulatorHost
{
    private CardLibrary? _cards;
    private CardLibrary Cards => _cards ??= new CardFileStorage(_cardDirectory).CreateLibrary();

    /// <inheritdoc/>
    public Task<CardSlotState> CardAsync(CardCommand command)
    {
        return RunAsync(() =>
        {
            LocalSession session = _session ?? throw new EmulatorHostException("No game is open.");
            CardSlotProfile slot = session.Controls.CardSlot
                ?? throw new EmulatorHostException("This device has no card slot.");
            SettleAutosave();
            try
            {
                CardSlotState result = Cards.ExecuteAsync(session.Machine, slot, command).GetAwaiter().GetResult();
                session.Save();
                RestartAutosave();
                return result;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                throw new EmulatorHostException($"The card library could not be updated: {exception.Message}");
            }
        });
    }

    /// <summary>
    /// Store the inserted card's contents if they changed; false (reported,
    /// not thrown) when that failed, and the session must not be saved past it.
    /// </summary>
    private bool SaveCard()
    {
        if (_session is null)
        {
            return true;
        }
        SettleAutosave();
        try
        {
            Cards.SaveAsync(_session.Machine).GetAwaiter().GetResult();
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _events?.OnStatus($"Saving the card failed, so the game was not saved: {exception.Message}");
            return false;
        }
    }

    /// <summary>Insert the card a restored session had inserted; returns a message for the player, or null.</summary>
    private string? ReconnectCard()
    {
        return _session is null ? null : Cards.ReconnectAsync(_session.Machine).GetAwaiter().GetResult();
    }

    private static string WithCard(string status, string? card)
    {
        return card is null ? status : $"{status} {card}";
    }
}
