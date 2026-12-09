// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;

namespace GeneralPlus.RuntimeBench;

/// <summary>
/// Command-line options: the game and optional save, an optional input
/// scenario, emulated seconds per run, the number of timed runs, and whether
/// to run guest code compiled (WebAssembly build only).
/// </summary>
internal sealed record BenchmarkOptions(string Game, string? Save, string? Script, int Seconds, int Runs, bool Compiled)
{
    public const string Usage = "usage: --game PATH [--save PATH] [--script SCENARIO] [--seconds N] [--runs N] [--compiled]";

    /// <summary>Parses the arguments; returns null for anything else or without <c>--game</c>.</summary>
    public static BenchmarkOptions? Parse(string[] args)
    {
        string? game = null;
        string? save = null;
        string? script = null;
        int seconds = 4;
        int runs = 5;
        bool compiled = false;
        for (int index = 0; index < args.Length; index++)
        {
            if (args[index] == "--compiled")
            {
                compiled = true;
                continue;
            }
            if (index + 1 >= args.Length)
            {
                return null;
            }
            string value = args[index + 1];
            switch (args[index])
            {
                case "--game":
                    game = value;
                    break;
                case "--save":
                    save = value;
                    break;
                case "--script":
                    script = value;
                    break;
                case "--seconds" when TryParseCount(value, out int parsed):
                    seconds = parsed;
                    break;
                case "--runs" when TryParseCount(value, out int parsed):
                    runs = parsed;
                    break;
                default:
                    return null;
            }
            index++;
        }
        return game is null ? null : new BenchmarkOptions(game, save, script, seconds, runs, compiled);
    }

    private static bool TryParseCount(string text, out int value)
    {
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= 1;
    }
}
