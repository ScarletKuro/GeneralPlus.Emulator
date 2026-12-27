// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Hosting;

/// <summary>What the player is told when a save was exported that could not be stored as usual.</summary>
public static class ExportStatus
{
    /// <summary>Only the exported file has the progress now.</summary>
    /// <param name="reason">Why storing failed.</param>
    /// <param name="cardLost">Whether the inserted card has changes that were not stored; a save does not contain the card.</param>
    public static string Describe(string reason, bool cardLost)
    {
        string card = cardLost ? " Changes on the inserted card are not in the file." : "";
        return $"Saving failed, so only an exported file has your current progress: {reason}{card}";
    }
}
