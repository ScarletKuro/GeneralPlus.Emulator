// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

/// <summary>An entry of the device profile list; <paramref name="Id"/> "auto" lets the ROM decide.</summary>
/// <param name="Imported">Whether the player imported it.</param>
/// <param name="CanRemove">Whether it can be removed: an imported one the game does not run with.</param>
internal sealed record ProfileItem(string Id, string Name, string? Detail = null, bool Imported = false, bool CanRemove = false)
{
    public static ProfileItem Of(ProfileChoice choice)
    {
        return new ProfileItem(choice.Controls.Id, choice.Controls.Name, choice.Detail, choice.Controls.Imported, choice.Controls.Imported && !choice.Running);
    }
}
