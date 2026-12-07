// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;

namespace GeneralPlus.RuntimeBench;

/// <summary>Command-line options: emulated seconds per run and the number of timed runs.</summary>
internal sealed record BenchmarkOptions(int Seconds, int Runs)
{
    /// <summary>Parses <c>--seconds N</c> and <c>--runs N</c>; returns null for anything else.</summary>
    public static BenchmarkOptions? Parse(string[] args)
    {
        int seconds = 4;
        int runs = 5;
        for (int index = 0; index < args.Length; index += 2)
        {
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
        }
        return new BenchmarkOptions(seconds, runs);
    }
}
