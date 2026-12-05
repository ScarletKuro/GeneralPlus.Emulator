// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

/// <summary>A two-contact quadrature rotary encoder turned by host input.</summary>
/// <param name="profile">The encoder's GPIO contacts and transition rate.</param>
public sealed class RotaryInput(RotaryProfile profile)
{
    private static readonly int[] Phases = [0, 1, 3, 2];
    private int _phase;
    private ulong _nextEdge;
    private ulong _lastCycles;

    /// <summary>Turning direction: positive and negative turn opposite ways, zero holds the current phase.</summary>
    public int Direction { get; set; }

    /// <summary>
    /// Advances the Gray-code phase at the profile's transition rate while turning
    /// and drives both contacts.
    /// </summary>
    /// <param name="machine">The emulated SoC whose input ports are driven.</param>
    /// <param name="cycles">Current machine cycle count.</param>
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
        ApplyPins(machine);
    }

    /// <summary>
    /// Stops the encoder at its first phase with no edge pending, as a fresh
    /// model starts, and drives the contacts to match: checkpoints do not hold
    /// the phase or edge timing.
    /// </summary>
    /// <param name="machine">The emulated SoC whose input ports are driven.</param>
    public void Reset(Gpl951xx machine)
    {
        Direction = 0;
        _phase = 0;
        _nextEdge = 0;
        _lastCycles = 0;
        ApplyPins(machine);
    }

    private void ApplyPins(Gpl951xx machine)
    {
        for (int bit = 0; bit < 2; bit++)
        {
            profile.Pins[bit].Apply(machine, (Phases[_phase] & (1 << bit)) != 0);
        }
    }
}
