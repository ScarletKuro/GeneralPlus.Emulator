// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Player.Tests;

internal static class PlayerViewModelExtensions
{
    /// <summary>Opens a ROM that needs no reading.</summary>
    /// <summary>Opens a ROM; where the player is asked for its device, with the one of the tests.</summary>
    public static async Task OpenRomAsync(this PlayerViewModel player, string name, byte[] rom)
    {
        await player.OpenRomAsync(name, () => Task.FromResult<byte[]?>(rom));
        await player.AnswerDeviceAsync();
    }

    /// <summary>Opens a waiting ROM of an unknown device with the one of the tests, or else the first.</summary>
    public static async Task AnswerDeviceAsync(this PlayerViewModel player)
    {
        if (player.AskingForDevice)
        {
            player.PendingProfile = player.ProfileItems.FirstOrDefault(item => item.Id == "chiikawa") ?? player.ProfileItems[0];
            await player.ApplyProfileAsync();
        }
    }
}
