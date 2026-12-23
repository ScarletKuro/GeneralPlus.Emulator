// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Player;

// The question asked when the running game could not be saved before something ends it.
internal sealed partial class PlayerViewModel
{
    private Func<bool, Task>? _endUnsavedGame;

    /// <summary>Whether the player is being asked about a game that could not be saved.</summary>
    public bool UnsavedOpen => _endUnsavedGame is not null;

    /// <summary>Why saving failed, as the host reported it.</summary>
    public string? UnsavedReason => Client.Status;

    /// <summary>What the button that gives up the progress says.</summary>
    public string DiscardLabel { get; private set; } = string.Empty;

    /// <summary>
    /// Asks what to do about the unsaved game, which stays open. <paramref name="end"/> tries again
    /// what would have ended it; it is passed whether to do so without saving.
    /// </summary>
    public void AskUnsaved(string discardLabel, Func<bool, Task> end)
    {
        CloseDialog();
        DiscardLabel = discardLabel;
        _endUnsavedGame = end;
        HoldGame();
    }

    /// <summary>Tries to save again, and goes on if that works.</summary>
    public Task RetryUnsavedAsync() => EndUnsavedGameAsync(false);

    /// <summary>Goes on without the progress since the last save.</summary>
    public Task DiscardUnsavedAsync() => EndUnsavedGameAsync(true);

    private async Task EndUnsavedGameAsync(bool discard)
    {
        if (_endUnsavedGame is { } end)
        {
            CloseDialog();
            await end(discard);
        }
    }
}
