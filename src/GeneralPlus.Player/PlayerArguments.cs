// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Player;

/// <summary>The command line: "[--data DIR] [--profiles DIR] [ROM]".</summary>
/// <param name="DataDirectory">Where settings and saves are.</param>
/// <param name="Rom">A game to open at the start.</param>
/// <param name="ProfileDirectory">Device profiles to use instead of those beside the app.</param>
internal sealed record PlayerArguments(string DataDirectory, string? Rom = null, string? ProfileDirectory = null)
{
    /// <summary>Read the command line; without --data, the folder beside the app is used.</summary>
    public static PlayerArguments Parse(IReadOnlyList<string> arguments)
    {
        string? data = null;
        string? rom = null;
        string? profiles = null;
        for (int index = 0; index < arguments.Count; index++)
        {
            bool hasValue = index + 1 < arguments.Count;
            if (arguments[index] == "--data" && hasValue)
            {
                data = Path.GetFullPath(arguments[++index]);
            }
            else if (arguments[index] == "--profiles" && hasValue)
            {
                profiles = Path.GetFullPath(arguments[++index]);
            }
            else
            {
                rom ??= arguments[index];
            }
        }
        return new PlayerArguments(data ?? PlayerData.FindDirectory(), rom, profiles);
    }
}
