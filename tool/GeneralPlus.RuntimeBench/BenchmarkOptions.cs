// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;

namespace GeneralPlus.RuntimeBench;

/// <summary>
/// Command-line options: emulated seconds per run, the number of timed runs,
/// and whether to run guest code compiled (WebAssembly build only).
/// </summary>
internal sealed record BenchmarkOptions(int Seconds, int Runs, bool Compiled)
{
    /// <summary>Parses <c>--seconds N</c>, <c>--runs N</c> and <c>--compiled</c>; returns null for anything else.</summary>
    public static BenchmarkOptions? Parse(string[] args)
    {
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
            if (index + 1 >= args.Length
                || !int.TryParse(args[index + 1], NumberStyles.None, CultureInfo.InvariantCulture, out int value)
                || value < 1)
            {
                return null;
            }
            switch (args[index])
            {
                case "--seconds":
                    seconds = value;
                    break;
                case "--runs":
                    runs = value;
                    break;
                default:
                    return null;
            }
            index++;
        }
        return new BenchmarkOptions(seconds, runs, compiled);
    }
}
