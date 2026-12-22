// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Player;

/// <summary>The command line: "[--data DIR] [--profiles DIR] [ROM]".</summary>
/// <param name="DataDirectory">Where settings and saves are.</param>
/// <param name="Rom">A game to open at the start.</param>
/// <param name="ProfileDirectory">Device profiles to use instead of the built-in ones.</param>
internal sealed record PlayerArguments(string DataDirectory, string? Rom = null, string? ProfileDirectory = null)
{
    /// <summary>Read the command line; without --data, the user's own folder is used.</summary>
    public static PlayerArguments Parse(IReadOnlyList<string> arguments)
    {
        var result = new PlayerArguments(PlayerData.DefaultDirectory);
        for (int index = 0; index < arguments.Count; index++)
        {
            bool hasValue = index + 1 < arguments.Count;
            if (arguments[index] == "--data" && hasValue)
            {
                result = result with { DataDirectory = Path.GetFullPath(arguments[++index]) };
            }
            else if (arguments[index] == "--profiles" && hasValue)
            {
                result = result with { ProfileDirectory = Path.GetFullPath(arguments[++index]) };
            }
            else if (result.Rom is null)
            {
                result = result with { Rom = arguments[index] };
            }
        }
        return result;
    }
}
