// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Player;

/// <summary>The command line: "[--data DIR] [ROM]".</summary>
internal sealed record PlayerArguments(string DataDirectory, string? Rom)
{
    /// <summary>Read the command line; a folder given with --data is used instead of the user's own.</summary>
    public static PlayerArguments Parse(IReadOnlyList<string> arguments)
    {
        string directory = PlayerData.DefaultDirectory;
        string? rom = null;
        for (int index = 0; index < arguments.Count; index++)
        {
            if (arguments[index] == "--data" && index + 1 < arguments.Count)
            {
                directory = Path.GetFullPath(arguments[++index]);
            }
            else
            {
                rom ??= arguments[index];
            }
        }
        return new PlayerArguments(directory, rom);
    }
}
