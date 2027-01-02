// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Hosting;

/// <summary>A device profile offered for the open game.</summary>
/// <param name="Controls">The profile.</param>
/// <param name="Use">When the game can run with it.</param>
/// <param name="Running">Whether the game runs with it now.</param>
public sealed record ProfileChoice(HandheldControls Controls, ProfileUse Use, bool Running)
{
    /// <summary>What the lists say below the name, or null.</summary>
    public string? Detail => Use switch
    {
        ProfileUse.AfterReopening => "Needs the ROM to be opened again.",
        ProfileUse.OtherGames => "For another kind of game.",
        _ => null
    };
}
