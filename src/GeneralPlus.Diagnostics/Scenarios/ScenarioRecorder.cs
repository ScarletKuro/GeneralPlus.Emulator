// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using GeneralPlus.Diagnostics.Traces;

namespace GeneralPlus.Diagnostics.Scenarios;

/// <summary>
/// Records resolved device actions into a scenario written to <paramref name="path"/>;
/// the host supplies completed-frame counts while holding its emulation lock.
/// </summary>
public sealed class ScenarioRecorder(ReplayScenario scenario, string path, Func<int> frame)
{
    private readonly Dictionary<string, int> _held = new(StringComparer.Ordinal);

    public void Record(InputCommand command)
    {
        bool impulse = InputActions.IsImpulse(command.Action);
        if (!impulse && _held.TryGetValue(command.Action, out int old) && old == command.Value)
        {
            return;
        }
        if (command.Action == InputActions.Release)
        {
            _held.Clear();
        }
        _held[command.Action] = command.Value;
        scenario.Events.Add(new InputEvent(frame(), command.Action, command.Value));
    }

    /// <summary>
    /// Writes the recording up to the last completed frame, asserting the
    /// machine, video, audio and flash state it ended with.
    /// </summary>
    public void Finish(int frames, FrameFingerprint final)
    {
        scenario.Assertions.AddRange([
            new(final.Frame, "machine", final.Machine), new(final.Frame, "video", final.Video),
            new(final.Frame, "audio", final.Audio), new(final.Frame, "flash", final.Flash)
        ]);
        // Actions after the final completed frame have not been emulated.
        scenario.Events.RemoveAll(input => input.Frame >= frames);
        scenario.Frames = frames;
        scenario.Screenshots = [frames];
        ScenarioFile.Write(path, scenario);
    }
}
