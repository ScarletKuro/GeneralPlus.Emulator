// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Diagnostics.Scenarios;

public sealed class ScenarioPlayback(ReplayScenario scenario, DeviceInputs inputs)
{
    private int _next;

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
