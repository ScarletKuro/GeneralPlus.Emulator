// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Diagnostics.Scenarios;

/// <summary>Applies a scenario's events to device inputs as frames are about to run, in order.</summary>
/// <param name="scenario">The scenario to play.</param>
/// <param name="inputs">The device inputs its actions apply to.</param>
public sealed class ScenarioPlayback(ReplayScenario scenario, DeviceInputs inputs)
{
    private int _next;

    /// <summary>Applies the events of zero-based <paramref name="frame"/>; call before every frame in order.</summary>
    /// <exception cref="InvalidOperationException">A frame with events was skipped.</exception>
    public void BeforeFrame(int frame)
    {
        while (_next < scenario.Events.Count && scenario.Events[_next].Frame == frame)
        {
            inputs.Apply(scenario.Events[_next++].Command);
        }
        if (_next < scenario.Events.Count && scenario.Events[_next].Frame < frame)
        {
            throw new InvalidOperationException("Playback skipped an input frame.");
        }
    }
}
