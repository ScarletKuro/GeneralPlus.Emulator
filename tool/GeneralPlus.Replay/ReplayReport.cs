// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using System.Text;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Diagnostics;
using GeneralPlus.Diagnostics.Traces;

namespace GeneralPlus.Replay;

/// <summary>
/// Writes the trace, the output directory's reports and a console summary:
/// frame cost, the slowest frames, watched values per step and host time per
/// emulated second, which is always the last line.
/// </summary>
internal static class ReplayReport
{
    private const int SlowestShown = 10;

    /// <summary>The trace goes to --trace, else into the output directory, else nowhere.</summary>
    public static void WriteTrace(ReplayOptions options, TraceSecond[] seconds)
    {
        string? path = options.Trace ?? (options.Output is null ? null : Path.Combine(options.Output, "trace.txt"));
        if (path is not null)
        {
            File.WriteAllLines(path, seconds.Select(second => second.ToString()));
        }
    }

    /// <summary>Throws when the fingerprints differ from an earlier trace; host times may differ.</summary>
    public static void CompareTrace(string path, TraceSecond[] seconds)
    {
        string[] expected = File.ReadAllLines(path);
        foreach (TraceSecond second in seconds)
        {
            if (second.Second >= expected.Length || TraceSecond.FingerprintOf(expected[second.Second]) != second.Fingerprint)
            {
                throw new VerificationException($"Trace mismatch at emulated second {second.Second}.");
            }
        }
        if (seconds.Length != expected.Length)
        {
            throw new VerificationException("Trace lengths differ; the run ended before the baseline.");
        }
    }

    public static void Write(ReplayOptions options, ReplayResult result, TextWriter console)
    {
        FrameRecord[] frames = result.Frames;
        if (options.Output is string output)
        {
            WriteCsv(Path.Combine(output, "frames.csv"), options, frames);
            FrameFingerprint[] fingerprints = [.. frames.Select(frame => frame.Fingerprint).OfType<FrameFingerprint>()];
            if (fingerprints.Length > 0)
            {
                File.WriteAllLines(Path.Combine(output, "frames.jsonl"),
                    fingerprints.Select(frame => DiagnosticJson.Serialize(frame, DiagnosticJsonContext.Default.FrameFingerprint)));
            }
            File.WriteAllText(Path.Combine(output, "report.json"), DiagnosticJson.Serialize(
                new ReplayReportDocument(1, Passed: true, Frames: frames.Length, Runs: options.Repeat, Scenario: result.Scenario,
                    Resumed: result.Resumed, DeterminismChecked: options.Repeat > 1, Deterministic: options.Repeat > 1 ? true : null,
                    BaselineMatched: options.Expect is not null, StepChecked: options.StepCheck ? true : null, Final: frames[^1].Fingerprint),
                ReplayJsonContext.Default.ReplayReportDocument));
        }

        double[] times = frames.Select(frame => frame.Milliseconds).Order().ToArray();
        string timing = options.Repeat > 1 ? $"fastest of {options.Repeat} runs" : "one run";
        console.WriteLine(Invariant($"{frames.Length} frames ({timing}): median {Percentile(times, 0.5):F2} ms, 95th percentile {Percentile(times, 0.95):F2} ms, max {times[^1]:F2} ms;"));
        double instructions = frames.Average(frame => (double)frame.Instructions);
        double skipped = frames.Average(frame => (double)frame.SkippedInstructions);
        console.WriteLine(Invariant(
            $"{instructions:F0} instructions per frame, {(instructions == 0 ? 0 : 100 * skipped / instructions):F1}% fast-forwarded; {frames.Average(frame => (double)frame.AllocatedBytes):F0} bytes allocated per frame."));
        if (result.LoopRecordings is { } recordings)
        {
            console.WriteLine(Invariant(
                $"Loop fast-forward recorded {recordings.Recordings} iterations, {recordings.Instructions} instructions; evidence fingerprint {recordings.Fingerprint:x16}."));
        }

        console.WriteLine("Slowest frames:");
        foreach (FrameRecord frame in frames.OrderByDescending(frame => frame.Milliseconds).Take(SlowestShown))
        {
            console.WriteLine(Invariant(
                $"  frame {frame.Frame,5} (step {frame.Step + 1}, {frame.Inputs}): {frame.Milliseconds:F2} ms, {frame.Instructions} instructions"));
        }

        if (options.Watches.Count > 0)
        {
            console.WriteLine("Watched words at the end of each step:");
            console.WriteLine($"  step  frame  inputs        {string.Join("  ", options.Watches.Select(address => $"{address:x4}"))}");
            foreach (FrameRecord frame in frames.Where(frame => frame.Frame == frames.Length - 1 || frames[frame.Frame + 1].Step != frame.Step))
            {
                string values = string.Join("  ", frame.Watches.Select(value => $"{value:x4}"));
                console.WriteLine($"  {frame.Step + 1,4}  {frame.Frame,5}  {frame.Inputs,-12}  {values}");
            }
        }

        if (options.StepCheck)
        {
            console.WriteLine("Instruction-stepped execution matched every frame.");
        }

        long[] hosts = result.Seconds.Select(second => second.HostMilliseconds).ToArray();
        console.WriteLine(Invariant($"Host time per emulated second: average {hosts.Sum() / hosts.Length} ms, worst {hosts.Max()} ms."));
    }

    private static void WriteCsv(string path, ReplayOptions options, FrameRecord[] frames)
    {
        var text = new StringBuilder();
        text.Append("frame,step,inputs,ms,instructions,skipped,allocated");
        foreach (uint address in options.Watches)
        {
            text.Append(CultureInfo.InvariantCulture, $",{address:x4}");
        }
        text.AppendLine();
        foreach (FrameRecord frame in frames)
        {
            text.Append(CultureInfo.InvariantCulture,
                $"{frame.Frame},{frame.Step + 1},\"{frame.Inputs.Replace("\"", "\"\"")}\",{frame.Milliseconds:F3},{frame.Instructions},{frame.SkippedInstructions},{frame.AllocatedBytes}");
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
        if (options?.Output is not string output || !Directory.Exists(output))
        {
            return;
        }
        try
        {
            string path = Path.Combine(output, "report.json");
            OutputProtection.EnsureDistinct([path], options.Inputs);
            File.WriteAllText(path, DiagnosticJson.Serialize(new ReplayReportDocument(1, Passed: false, Error: error, ExitCode: exitCode),
                ReplayJsonContext.Default.ReplayReportDocument));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Console.Error.WriteLine($"Could not write failure report: {exception.Message}");
        }
    }
}
