// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

/// <summary>
/// The device profiles in the "profiles" folder beside the app, where they can be edited and
/// added to. The app carries the same ones for when that folder is gone or has a mistake in it.
/// </summary>
/// <param name="Catalog">The profiles to use.</param>
/// <param name="Problem">Why the folder is not used, for the player to read, or null.</param>
internal sealed record PlayerProfiles(DeviceProfileCatalog Catalog, string? Problem)
{
    /// <summary>The folder the app's profiles are in.</summary>
    public static string DefaultDirectory => Path.Combine(PlayerData.AppFolder(AppContext.BaseDirectory), "profiles");

    /// <summary>Loads a folder's profiles, or the built-in ones where that is not possible.</summary>
    public static PlayerProfiles Load(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return new PlayerProfiles(BuiltIn(), null);
        }
        try
        {
            return new PlayerProfiles(DeviceProfileCatalog.LoadDirectory(directory), null);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            // What to fix comes first: a narrow window cuts the end off.
            return new PlayerProfiles(BuiltIn(), $"{exception.Message} Using the built-in profiles until this is fixed.");
        }
    }

    private static DeviceProfileCatalog BuiltIn() => EmbeddedProfiles.Load(typeof(PlayerProfiles).Assembly);
}
