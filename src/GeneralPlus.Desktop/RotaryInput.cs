// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;

namespace GeneralPlus.Desktop;

internal sealed class RotaryInput(RotaryProfile profile)
{
    private static readonly int[] Phases = [0, 1, 3, 2];
    private int _phase;
    private ulong _nextEdge;
    private ulong _lastCycles;

    public int Direction { get; set; }

    public void Sample(Gpl951xx machine, ulong cycles)
    {
        if (cycles < _lastCycles)
        {
            _nextEdge = cycles;
        }
        _lastCycles = cycles;
        if (Direction != 0 && cycles >= _nextEdge)
        {
            _phase = (_phase + (Direction > 0 ? 1 : 3)) & 3;
            _nextEdge = cycles + Gpl951xx.TimebaseHz / (ulong)profile.TransitionsPerSecond;
        }
        for (int bit = 0; bit < 2; bit++)
        {
            profile.Pins[bit].Apply(machine, (Phases[_phase] & (1 << bit)) != 0);
        }
    }
}
