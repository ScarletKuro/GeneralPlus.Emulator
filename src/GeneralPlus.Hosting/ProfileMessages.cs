// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Hosting;

/// <summary>What every frontend says about changing device profiles.</summary>
public static class ProfileMessages
{
    /// <summary>After choosing a profile the running game cannot switch to.</summary>
    public const string Reopen = "Open the ROM again to use the chosen device profile.";

    /// <summary>Below a profile that restarts the device.</summary>
    public const string Restart = "Applying this profile restarts the device. In-game saved progress is kept; unsaved changes may be lost. Date/time setup may appear again.";

    /// <summary>Above the devices for a ROM no profile lists.</summary>
    public const string UnknownRom = "Which device is this ROM from?";

    /// <summary>Says why the player is asked for the device of the ROM file <paramref name="romName"/>.</summary>
    public static string ChooseFor(string romName) => $"No device profile lists {romName}. Choose its device or import a profile.";

    /// <summary>After the devices for a ROM no profile lists, before the link to ask for one.</summary>
    public const string NotListed = "Not listed? This device isn't supported yet.";

    /// <summary>The link to <see cref="BuildInfo.DeviceRequestUrl"/>.</summary>
    public const string RequestDevice = "Request it on GitHub";

    /// <summary>In place of the list when a search finds no profile.</summary>
    public const string NoneFound = "No device matches.";

    /// <summary>In place of the list when no profile fits a ROM.</summary>
    public const string NoneFits = "No installed profile fits this ROM. Import one for it.";

    /// <summary>For a file that no board could start.</summary>
    public const string NotRecognised = "It is not recognised as a game for these chips.";

    /// <summary>Below the automatic choice.</summary>
    public static string Automatic(HandheldControls detected) => $"Detected: {detected.Name}";

    /// <summary>After importing a profile the open game cannot use.</summary>
    public static string ForOtherGames(HandheldControls imported)
    {
        return $"Imported {imported.Name}, but this game cannot use it: it is for another kind of cartridge.";
    }

    /// <summary>Why a file was not imported.</summary>
    public static string NotImported(string fileName, Exception reason) => $"{fileName} was not imported: {reason.Message}";
}
