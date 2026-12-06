// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

/// <summary>A two-contact quadrature encoder moved by host input, optionally with bounded travel.</summary>
/// <param name="profile">The encoder's GPIO contacts and transition rate.</param>
public sealed class RotaryInput(RotaryProfile profile)
{
    private int _phase;
    private ulong _nextEdge;
    private ulong _lastCycles;

    /// <summary>Turning direction: positive and negative turn opposite ways, zero holds the current phase.</summary>
    public int Direction { get; set; }

    /// <summary>Position in encoder steps, starting at zero; bounded when the profile specifies a travel limit.</summary>
    public int Position { get; private set; }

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
            _nextEdge = cycles + Gpl951xx.FrameCycles * (ulong)profile.EntryFrames;
        }
        _lastCycles = cycles;
        if (Direction != 0 && cycles >= _nextEdge)
        {
            int step = Direction > 0 ? 1 : -1;
            if (profile.MaximumPosition is not { } maximum || Position + step >= 0 && Position + step <= maximum)
            {
                Position += step;
                _phase = (_phase + (step > 0 ? 1 : 3)) & 3;
                _nextEdge = cycles + Gpl951xx.TimebaseHz / (ulong)profile.TransitionsPerSecond;
            }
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
        Position = 0;
        _phase = 0;
        _nextEdge = machine.Cycles + Gpl951xx.FrameCycles * (ulong)profile.EntryFrames;
        _lastCycles = machine.Cycles;
        ApplyPins(machine);
    }

    private void ApplyPins(Gpl951xx machine)
    {
        for (int bit = 0; bit < 2; bit++)
        {
            profile.Pins[bit].Apply(machine, (profile.Phases[_phase] & (1 << bit)) != 0);
        }
    }
}
