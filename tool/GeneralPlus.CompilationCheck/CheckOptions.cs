// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;

namespace GeneralPlus.CompilationCheck;

/// <summary>
/// Command line: <c>regressions</c>, or <c>verify GAME [--save SAVE] [--frames N]</c>.
/// A null <see cref="Game"/> means the regression programs.
/// </summary>
internal sealed record CheckOptions(string? Game, string? Save, int Frames)
{
    public const string Usage = "usage: regressions | verify GAME [--save SAVE] [--frames N]";

    private const int DefaultFrames = 600;

    /// <summary>Parses the arguments; returns null for anything else.</summary>
    public static CheckOptions? Parse(string[] args)
    {
        if (args is ["regressions"])
        {
            return new CheckOptions(null, null, 0);
        }
        if (args.Length < 2 || args[0] != "verify")
        {
            return null;
        }
        string? save = null;
        int frames = DefaultFrames;
        for (int index = 2; index < args.Length; index += 2)
        {
            if (index + 1 >= args.Length)
            {
                return null;
            }
            switch (args[index])
            {
                case "--save":
                    save = args[index + 1];
                    break;
                case "--frames":
                    if (!int.TryParse(args[index + 1], NumberStyles.None, CultureInfo.InvariantCulture, out frames) || frames < 1)
                    {
                        return null;
                    }
                    break;
                default:
                    return null;
            }
        }
        return new CheckOptions(args[1], save, frames);
    }
}
