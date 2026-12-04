// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices;

namespace GeneralPlus.Diagnostics;

public static class DivergenceReport
{
    public static void Write(string directory, FrameSnapshot? expected, FrameSnapshot actual, string reason)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "difference.json"), DiagnosticJson.Serialize(new
        {
            Version = 1,
            Reason = reason,
            Frame = actual.Fingerprint.Frame,
            Expected = expected?.Fingerprint,
            Actual = actual.Fingerprint,
            Memory = expected is null ? [] : Differences(expected, actual)
        }));
        WriteSide(directory, "actual", actual);
        if (expected is not null)
        {
            WriteSide(directory, "expected", expected);
        }
    }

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
        File.WriteAllText(Path.Combine(directory, name + ".json"), DiagnosticJson.Serialize(new
        {
            snapshot.Fingerprint,
            snapshot.Registers,
            snapshot.Cpu,
            snapshot.RecentEvents
        }));
        File.WriteAllBytes(Path.Combine(directory, name + ".state"), snapshot.State);
        File.WriteAllBytes(Path.Combine(directory, name + ".memory"), MemoryMarshal.AsBytes(snapshot.Memory.AsSpan()).ToArray());
        File.WriteAllBytes(Path.Combine(directory, name + ".pcm"), MemoryMarshal.AsBytes(snapshot.Audio.AsSpan()).ToArray());
        PngWriter.Write(Path.Combine(directory, name + ".png"), snapshot.Pixels, snapshot.Width, snapshot.Height);
    }
}
