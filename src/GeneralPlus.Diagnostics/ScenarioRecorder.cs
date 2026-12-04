// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Diagnostics;

/// <summary>Records resolved device actions; the host supplies completed-frame counts while holding its emulation lock.</summary>
public sealed class ScenarioRecorder(ReplayScenario scenario, Func<int> frame)
{
    private readonly Dictionary<string, int> _held = new(StringComparer.Ordinal);

    public void Record(InputCommand command)
    {
        bool impulse = command.Action is "motion.shake" or "motion.throw" or "release";
        if (!impulse && _held.TryGetValue(command.Action, out int old) && old == command.Value)
        {
            return;
        }
        if (command.Action == "release")
        {
            _held.Clear();
        }
        _held[command.Action] = command.Value;
        scenario.Events.Add(new InputEvent(frame(), command.Action, command.Value));
    }

    public void Finish(string path, int frames)
    {
        // Actions after the final completed frame have not been emulated.
        scenario.Events.RemoveAll(input => input.Frame >= frames);
        scenario.Frames = frames;
        scenario.Screenshots = [frames];
        ScenarioFile.Write(path, scenario);
    }
}
