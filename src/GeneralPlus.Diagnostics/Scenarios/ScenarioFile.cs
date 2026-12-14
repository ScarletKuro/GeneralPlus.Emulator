// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using GeneralPlus.Devices;

namespace GeneralPlus.Diagnostics.Scenarios;

/// <summary>The shared scenario format plus import of the two historical text formats.</summary>
public static class ScenarioFile
{
    /// <summary>
    /// Reads a JSON scenario, or imports a text input script whose button and
    /// direction names resolve against <paramref name="controls"/>.
    /// </summary>
    /// <remarks>
    /// A JSON scenario that names a profile plays only on a machine with that
    /// profile's controls: run on another device's ROM, its inputs would drive
    /// different wiring through a different game.
    /// </remarks>
    /// <exception cref="FormatException">The scenario is malformed or inconsistent, or names another profile than <paramref name="controls"/>.</exception>
    public static ReplayScenario Read(string path, HandheldControls controls)
    {
        string text = File.ReadAllText(path);
        ReplayScenario scenario;
        if (IsJson(text))
        {
            scenario = DiagnosticJson.Deserialize(text, DiagnosticJsonContext.Default.ReplayScenario);
            if (scenario.Profile is string profile && !profile.Equals(controls.Id, StringComparison.OrdinalIgnoreCase))
            {
                throw new FormatException($"The scenario is for the {profile} profile, but the ROM selects {controls.Id}: "
                    + $"its image is not one the {profile} profile lists. Select the {profile} profile explicitly to play it anyway.");
            }
        }
        else
        {
            scenario = ReadLegacy(text, controls);
            scenario.Name = Path.GetFileNameWithoutExtension(path);
            scenario.FromTextScript = true;
        }
        scenario.Validate();
        return scenario;
    }

    /// <summary>
    /// Reads a JSON scenario without a board, for what it declares (profile,
    /// initial save); returns null for a text script, which declares nothing.
    /// </summary>
    public static ReplayScenario? TryReadJson(string path)
    {
        string text = File.ReadAllText(path);
        if (!IsJson(text))
        {
            return null;
        }
        ReplayScenario scenario = DiagnosticJson.Deserialize(text, DiagnosticJsonContext.Default.ReplayScenario);
        scenario.Validate();
        return scenario;
    }

    /// <summary>Validates <paramref name="scenario"/> and writes it as JSON to <paramref name="path"/>.</summary>
    /// <exception cref="FormatException">The scenario is inconsistent.</exception>
    public static void Write(string path, ReplayScenario scenario)
    {
        scenario.Validate();
        File.WriteAllText(path, DiagnosticJson.Serialize(scenario, DiagnosticJsonContext.Default.ReplayScenario));
    }

    private static bool IsJson(string text)
    {
        return text.TrimStart().StartsWith('{');
    }

    private static ReplayScenario ReadLegacy(string text, HandheldControls controls)
    {
        var scenario = new ReplayScenario { Profile = controls.Id };
        string[] lines = text.Split('\n');
        var held = new HashSet<string>(StringComparer.Ordinal);
        bool? csv = null;
        foreach ((string source, int line) in lines.Select((source, line) => (source, line + 1)))
        {
            string value = source.Split('#')[0].Trim();
            if (value.Length == 0)
            {
                continue;
            }
            int comma = value.IndexOf(',');
            bool rowIsCsv = comma >= 0 && int.TryParse(value[..comma], out _);
            csv ??= rowIsCsv;
            if (csv.Value)
            {
                string[] fields = value.Split(',', StringSplitOptions.TrimEntries);
                if (fields.Length != 3 || !int.TryParse(fields[0], out int frame) || frame < 0
                    || !int.TryParse(fields[1], out int button) || !int.TryParse(fields[2], out int down) || down is not (0 or 1))
                {
                    throw new FormatException($"Line {line}: expected frame,button,down.");
                }
                string action = controls.SlotAction(button)
                    ?? throw new FormatException($"Line {line}: input slot {button} is not wired on {controls.Id}.");
                scenario.Events.Add(new InputEvent(frame, action, down));
                scenario.Frames = Math.Max(scenario.Frames, checked(frame + 1));
                continue;
            }
            string[] parts = value.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
            if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int frames) || frames <= 0)
            {
                throw new FormatException($"Line {line}: expected positive FRAMES followed by inputs.");
            }
            string[] names = parts.Length == 1 || parts[1] == "-" ? [] : parts[1].Split(',', StringSplitOptions.TrimEntries);
            var wanted = new HashSet<string>(StringComparer.Ordinal);
            foreach (string name in names)
            {
                string action = InputActions.Directions.Contains(name) ? InputActions.DirectionPrefix + name
                    : name.Contains('.') ? name : InputActions.Button(name);
                wanted.Add(action);
            }
            foreach (string release in held.Except(wanted))
            {
                scenario.Events.Add(new InputEvent(scenario.Frames, release, 0));
            }
            foreach (string press in wanted.Except(held))
            {
                scenario.Events.Add(new InputEvent(scenario.Frames, press, 1));
            }
            held = wanted;
            scenario.Frames = checked(scenario.Frames + frames);
            scenario.Screenshots.Add(scenario.Frames);
        }
        if (csv == true)
        {
            scenario.Events = scenario.Events.OrderBy(input => input.Frame).ToList();
            scenario.Screenshots.Add(scenario.Frames);
        }
        return scenario;
    }
}
