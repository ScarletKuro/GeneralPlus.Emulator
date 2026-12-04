// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;

namespace GeneralPlus.Replay;

/// <summary>
/// Reads an input script: one step per line, "FRAMES INPUTS", where INPUTS is
/// "-" for none or a comma-separated list such as "right" or "up,A". Blank
/// lines and lines starting with # are ignored.
/// </summary>
internal static class InputScript
{
    public static IReadOnlyList<InputStep> Read(string path)
    {
        var steps = new List<InputStep>();
        string[] lines = File.ReadAllLines(path);
        for (int index = 0; index < lines.Length; index++)
        {
            string line = lines[index].Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }
            string[] parts = line.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
            if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int frames) || frames <= 0)
            {
                throw new FormatException($"{path}({index + 1}): a step starts with a positive frame count.");
            }
            string inputs = parts.Length > 1 ? parts[1].Trim() : "-";
            string[] names = inputs == "-"
                ? []
                : inputs.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            steps.Add(new InputStep(index + 1, frames, names));
        }
        if (steps.Count == 0)
        {
            throw new FormatException($"{path}: the script has no steps.");
        }
        return steps;
    }
}
