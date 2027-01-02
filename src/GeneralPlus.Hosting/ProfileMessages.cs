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

    /// <summary>Below the automatic choice.</summary>
    public static string Automatic(EmulatorClient client)
    {
        string name = client.AutomaticControls?.Name ?? "";
        return client.AutomaticProfileMatched ? $"Detected: {name}" : $"No fingerprint match. Uses {name}.";
    }

    /// <summary>After importing a profile the open game cannot use.</summary>
    public static string ForOtherGames(HandheldControls imported)
    {
        return $"Imported {imported.Name}, but this game cannot use it: it is for another kind of cartridge.";
    }

    /// <summary>Why a file was not imported.</summary>
    public static string NotImported(string fileName, Exception reason) => $"{fileName} was not imported: {reason.Message}";
}
