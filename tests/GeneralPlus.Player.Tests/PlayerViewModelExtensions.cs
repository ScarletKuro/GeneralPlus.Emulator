// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Player.Tests;

internal static class PlayerViewModelExtensions
{
    /// <summary>Opens a ROM that needs no reading.</summary>
    public static Task OpenRomAsync(this PlayerViewModel player, string name, byte[] rom)
    {
        return player.OpenRomAsync(name, () => Task.FromResult<byte[]?>(rom));
    }
}
