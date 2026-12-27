// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Diagnostics;

namespace GeneralPlus.Replay;

/// <summary>The files a replay writes into its output directory.</summary>
internal static class ReplayOutput
{
    public const string Divergence = "divergence";

    private static readonly string[] Names =
        ["run.json", "metadata.json", "report.json", "frames.csv", "frames.jsonl", "frames.jsonl.gz", "trace.txt"];

    /// <summary>
    /// Creates the directory, or removes what an earlier replay wrote there: a later comparison
    /// must not find another run's files beside this run's report. Other files stay.
    /// </summary>
    public static void Prepare(string output, string?[] inputs)
    {
        Directory.CreateDirectory(output);
        string divergence = Path.Combine(output, Divergence);
        string[] earlier =
        [
            .. Names.Select(name => Path.Combine(output, name)),
            .. Directory.GetFiles(output, "step-*-frame-*.png"),
            .. Directory.Exists(divergence) ? Directory.GetFiles(divergence) : []
        ];
        OutputProtection.EnsureDistinct(earlier, inputs);
        foreach (string file in earlier)
        {
            File.Delete(file);
        }
        if (Directory.Exists(divergence) && !Directory.EnumerateFileSystemEntries(divergence).Any())
        {
            Directory.Delete(divergence);
        }
    }
}
