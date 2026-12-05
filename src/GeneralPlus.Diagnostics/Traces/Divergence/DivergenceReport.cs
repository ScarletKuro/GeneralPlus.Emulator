// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices;

namespace GeneralPlus.Diagnostics.Traces.Divergence;

/// <summary>Writes the files that explain where two runs first diverged.</summary>
public static class DivergenceReport
{
    /// <summary>
    /// Writes <c>difference.json</c> to <paramref name="directory"/>, and for each side its
    /// JSON summary, machine state, memory, PCM audio and screenshot.
    /// </summary>
    /// <param name="directory">The directory to create and write.</param>
    /// <param name="expected">The baseline frame; null when an assertion failed without one.</param>
    /// <param name="actual">The frame that failed.</param>
    /// <param name="reason">Why the frame failed, for the summary.</param>
    public static void Write(string directory, FrameSnapshot? expected, FrameSnapshot actual, string reason)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "difference.json"), DiagnosticJson.Serialize(
            new DivergenceSummary(1, reason, actual.Fingerprint.Frame, expected?.Fingerprint, actual.Fingerprint,
                expected is null ? [] : Differences(expected, actual)),
            DiagnosticJsonContext.Default.DivergenceSummary));
        WriteSide(directory, "actual", actual);
        if (expected is not null)
        {
            WriteSide(directory, "expected", expected);
        }
    }

    /// <summary>The memory, palette and sprite words that differ between two frames.</summary>
    public static MemoryDifference[] Differences(FrameSnapshot expected, FrameSnapshot actual)
    {
        var differences = new List<MemoryDifference>();
        Compare("memory", expected.Memory, actual.Memory, differences);
        Compare("palette", expected.Palette, actual.Palette, differences);
        Compare("sprites", expected.Sprites, actual.Sprites, differences);
        return differences.ToArray();
    }

    private static void Compare(string space, ushort[] expected, ushort[] actual, List<MemoryDifference> differences)
    {
        for (int index = 0; index < Math.Min(expected.Length, actual.Length); index++)
        {
            if (expected[index] != actual[index])
            {
                differences.Add(new MemoryDifference(space, (uint)index, expected[index], actual[index]));
            }
        }
    }

    private static void WriteSide(string directory, string name, FrameSnapshot snapshot)
    {
        File.WriteAllText(Path.Combine(directory, name + ".json"), DiagnosticJson.Serialize(
            new DivergenceSide(snapshot.Fingerprint, snapshot.Registers, snapshot.Cpu, snapshot.RecentEvents),
            DiagnosticJsonContext.Default.DivergenceSide));
        File.WriteAllBytes(Path.Combine(directory, name + ".state"), snapshot.State);
        File.WriteAllBytes(Path.Combine(directory, name + ".memory"), MemoryMarshal.AsBytes(snapshot.Memory.AsSpan()).ToArray());
        File.WriteAllBytes(Path.Combine(directory, name + ".pcm"), MemoryMarshal.AsBytes(snapshot.Audio.AsSpan()).ToArray());
        PngWriter.Write(Path.Combine(directory, name + ".png"), snapshot.Pixels, snapshot.Width, snapshot.Height);
    }
}
