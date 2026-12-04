// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using System.Text;
using GeneralPlus.Diagnostics;

namespace GeneralPlus.Replay;

/// <summary>Writes frames.csv and prints a summary: frame cost, the slowest frames and watched values per step.</summary>
internal static class ReplayReport
{
    private const int SlowestShown = 10;

    public static void Write(ReplayOptions options, IReadOnlyList<FrameRecord> frames,
        ReplayRunner runner, TextWriter console)
    {
        WriteCsv(Path.Combine(options.Output, "frames.csv"), options, frames);
        File.WriteAllLines(Path.Combine(options.Output, "frames.jsonl"), frames.Select(frame => DiagnosticJson.Serialize(frame.Fingerprint, DiagnosticJsonContext.Default.FrameFingerprint)));
        File.WriteAllText(Path.Combine(options.Output, "report.json"), DiagnosticJson.Serialize(
            new ReplayReportDocument(1, Passed: true, Frames: frames.Count, Runs: options.Repeat, Scenario: runner.ScenarioName,
                Resumed: runner.Resumed, DeterminismChecked: options.Repeat > 1, Deterministic: options.Repeat > 1 ? true : null,
                BaselineMatched: options.Expect is not null, Final: frames[^1].Fingerprint),
            ReplayJsonContext.Default.ReplayReportDocument));

        double[] times = frames.Select(frame => frame.Milliseconds).Order().ToArray();
        string timing = options.Repeat > 1 ? $"fastest of {options.Repeat} runs" : "one run";
        console.WriteLine(Invariant($"{frames.Count} frames ({timing}): median {Percentile(times, 0.5):F2} ms, 95th percentile {Percentile(times, 0.95):F2} ms, max {times[^1]:F2} ms;"));
        console.WriteLine(Invariant($"{frames.Average(frame => (double)frame.Instructions):F0} instructions per frame."));

        console.WriteLine("Slowest frames:");
        foreach (FrameRecord frame in frames.OrderByDescending(frame => frame.Milliseconds).Take(SlowestShown))
        {
            console.WriteLine(Invariant(
                $"  frame {frame.Frame,5} (step {frame.Step + 1}, {frame.Inputs}): {frame.Milliseconds:F2} ms, {frame.Instructions} instructions"));
        }

        if (options.Watches.Count == 0)
        {
            return;
        }
        console.WriteLine("Watched words at the end of each step:");
        console.WriteLine("  step  frame  inputs        " + string.Join("  ", options.Watches.Select(address => $"{address:x4}")));
        foreach (FrameRecord frame in frames.Where(frame => frame.Frame == frames.Count - 1 || frames[frame.Frame + 1].Step != frame.Step))
        {
            string values = string.Join("  ", frame.Watches.Select(value => $"{value:x4}"));
            console.WriteLine($"  {frame.Step + 1,4}  {frame.Frame,5}  {frame.Inputs,-12}  {values}");
        }
    }

    private static void WriteCsv(string path, ReplayOptions options,
        IReadOnlyList<FrameRecord> frames)
    {
        var text = new StringBuilder();
        text.Append("frame,step,inputs,ms,instructions");
        foreach (uint address in options.Watches)
        {
            text.Append(CultureInfo.InvariantCulture, $",{address:x4}");
        }
        text.AppendLine();
        foreach (FrameRecord frame in frames)
        {
            text.Append(CultureInfo.InvariantCulture,
                $"{frame.Frame},{frame.Step + 1},\"{frame.Inputs.Replace("\"", "\"\"")}\",{frame.Milliseconds:F3},{frame.Instructions}");
            foreach (ushort value in frame.Watches)
            {
                text.Append(CultureInfo.InvariantCulture, $",{value}");
            }
            text.AppendLine();
        }
        File.WriteAllText(path, text.ToString());
    }

    private static double Percentile(double[] sorted, double fraction)
    {
        return sorted[Math.Min(sorted.Length - 1, (int)(sorted.Length * fraction))];
    }

    private static string Invariant(FormattableString text)
    {
        return text.ToString(CultureInfo.InvariantCulture);
    }

    public static void WriteFailure(ReplayOptions? options, string error, int exitCode)
    {
        if (options is null || !Directory.Exists(options.Output))
        {
            return;
        }
        try
        {
            string path = Path.Combine(options.Output, "report.json");
            OutputProtection.EnsureDistinct([path], [options.Rom, options.Boot, options.Save, options.Script, options.Expect]);
            File.WriteAllText(path, DiagnosticJson.Serialize(new ReplayReportDocument(1, Passed: false, Error: error, ExitCode: exitCode),
                ReplayJsonContext.Default.ReplayReportDocument));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Console.Error.WriteLine("Could not write failure report: " + exception.Message);
        }
    }
}
