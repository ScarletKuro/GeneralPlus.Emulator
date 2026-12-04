// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using System.Text;

namespace GeneralPlus.Replay;

/// <summary>Writes frames.csv and prints a summary: frame cost, the slowest frames and watched values per step.</summary>
internal static class ReplayReport
{
    private const int SlowestShown = 10;

    public static void Write(ReplayOptions options, IReadOnlyList<InputStep> steps, IReadOnlyList<FrameRecord> frames,
        TextWriter console)
    {
        WriteCsv(Path.Combine(options.Output, "frames.csv"), options, steps, frames);

        double[] times = frames.Select(frame => frame.Milliseconds).Order().ToArray();
        string timing = options.Repeat > 1 ? $"fastest of {options.Repeat} runs" : "one run";
        console.WriteLine(Invariant($"{frames.Count} frames ({timing}): median {Percentile(times, 0.5):F2} ms, 95th percentile {Percentile(times, 0.95):F2} ms, max {times[^1]:F2} ms;"));
        console.WriteLine(Invariant($"{frames.Average(frame => (double)frame.Instructions):F0} instructions per frame."));

        console.WriteLine("Slowest frames:");
        foreach (FrameRecord frame in frames.OrderByDescending(frame => frame.Milliseconds).Take(SlowestShown))
        {
            console.WriteLine(Invariant(
                $"  frame {frame.Frame,5} (step {frame.Step + 1}, {steps[frame.Step].Description}): {frame.Milliseconds:F2} ms, {frame.Instructions} instructions"));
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
            console.WriteLine($"  {frame.Step + 1,4}  {frame.Frame,5}  {steps[frame.Step].Description,-12}  {values}");
        }
    }

    private static void WriteCsv(string path, ReplayOptions options, IReadOnlyList<InputStep> steps,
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
                $"{frame.Frame},{frame.Step + 1},{steps[frame.Step].Description},{frame.Milliseconds:F3},{frame.Instructions}");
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
}
