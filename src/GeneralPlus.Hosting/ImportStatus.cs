// SPDX-License-Identifier: GPL-2.0-or-later

namespace GeneralPlus.Hosting;

/// <summary>What the player reads after a save replaced the open game's.</summary>
public static class ImportStatus
{
    /// <summary>The status line.</summary>
    /// <param name="done">What happened, such as "Imported the save".</param>
    /// <param name="resumed">Whether the device continues exactly where the save was taken.</param>
    /// <param name="startStatus">How the device started.</param>
    public static string Describe(string done, bool resumed, string startStatus)
    {
        return resumed ? $"{done}. {startStatus}"
            : $"{done}, but only the game's own progress: its exact position could not be restored, so the device restarted. "
                + "Options → Restore previous save goes back.";
    }
}
