// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

/// <summary>A two-contact quadrature encoder moved by host input, optionally with bounded travel.</summary>
/// <param name="profile">The encoder's GPIO contacts and transition rate.</param>
public sealed class RotaryInput(RotaryProfile profile)
{
    private const ulong FramesPerSecond = 30;
    private int _phase;
    private ulong _nextEdge;
    private ulong _lastCycles;
    private int _pendingSteps;
    private int _pendingRate;
    private int _pressed;
    private ulong _nextDetent;
    private Queue<(int Steps, int Rate)> _movements = new();

    /// <summary>
    /// Turning direction while held: positive and negative turn opposite ways, zero stops. A handle
    /// with detents clicks once at once, however short the press, and then repeats.
    /// </summary>
    public int Direction
    {
        get;
        set
        {
            if (value != 0 && value != field)
            {
                _pressed = value;
            }
            field = value;
        }
    }

    /// <summary>
    /// Where a sliding accessory is held, in encoder steps; the encoder moves there at the profile's
    /// rate. Null for a handle, which turns by <see cref="Direction"/> and <see cref="TurnBy"/>.
    /// </summary>
    public int? Target { get; set; }

    /// <summary>Position in encoder steps, starting at zero; bounded when the profile specifies a travel limit.</summary>
    public int Position { get; private set; }

    /// <summary>
    /// Whether the encoder has anywhere to go. While it has not, <see cref="Sample"/> changes nothing,
    /// so it need not be called.
    /// </summary>
    public bool Moving => Direction != 0 || _pressed != 0 || _pendingSteps != 0 || _movements.Count != 0
        || (Target is { } target && target != Position);

    /// <summary>Encoder edges per second while turning.</summary>
    public int TransitionsPerSecond { get; private set; } = profile.TransitionsPerSecond;

    /// <summary>Changes turning speed without moving the contacts or resetting position.</summary>
    public void SetSpeed(int transitionsPerSecond, IAccessoryMachine machine)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(transitionsPerSecond, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(transitionsPerSecond, 48000);
        if (TransitionsPerSecond == transitionsPerSecond)
        {
            return;
        }
        TransitionsPerSecond = transitionsPerSecond;
        if (_pendingSteps == 0 && _movements.Count == 0)
        {
            _nextEdge = Math.Min(_nextEdge, machine.Cycles + (machine.CyclesPerSecond / (ulong)transitionsPerSecond));
        }
    }

    /// <summary>Queues a finite signed movement; a stationary pointer cannot keep the encoder turning.</summary>
    public void TurnBy(int steps)
    {
        if (steps != 0)
        {
            _movements.Enqueue((steps, TransitionsPerSecond));
        }
    }

    /// <summary>
    /// Stops held and queued movement. A handle between two detents still goes on to the next one,
    /// as it cannot rest there.
    /// </summary>
    public void Stop()
    {
        Direction = 0;
        _pressed = 0;
        _movements.Clear();
        int past = Position % profile.TransitionsPerDetent;
        if (_pendingSteps == 0 || past == 0)
        {
            _pendingSteps = 0;
        }
        else
        {
            int ahead = _pendingSteps > 0 ? profile.TransitionsPerDetent : -profile.TransitionsPerDetent;
            _pendingSteps = (ahead - past) % profile.TransitionsPerDetent;
        }
    }

    // One click for the press, then more while it lasts. The first repeat waits twice as long, so
    // that an unhurried press is still one click.
    private void TurnHeldHandle(IAccessoryMachine machine, ulong cycles)
    {
        ulong interval = machine.CyclesPerSecond / (ulong)profile.DetentsPerSecond;
        int direction = _pressed;
        if (direction != 0)
        {
            _nextDetent = cycles + (2 * interval);
        }
        else if (Direction != 0 && cycles >= _nextDetent)
        {
            direction = Direction;
            _nextDetent = cycles + interval;
        }
        _pressed = 0;
        _pendingSteps = direction * profile.TransitionsPerDetent;
        _pendingRate = TransitionsPerSecond;
    }

    /// <summary>Machine time before which sampling changes nothing the machine can observe.</summary>
    internal ulong NextChange
    {
        get
        {
            // Contacts never change before the next edge. A held handle between two clicks also
            // waits for the next click.
            bool betweenClicks = Target is null && _pendingSteps == 0 && _movements.Count == 0 && _pressed == 0
                && profile.TransitionsPerDetent > 1;
            return betweenClicks ? Math.Max(_nextEdge, _nextDetent) : _nextEdge;
        }
    }

    /// <summary>
    /// Advances the Gray-code phase at the profile's transition rate while turning
    /// and drives both contacts.
    /// </summary>
    /// <param name="machine">The emulated SoC whose input ports are driven.</param>
    /// <param name="cycles">Current machine cycle count.</param>
    public void Sample(IAccessoryMachine machine, ulong cycles)
    {
        if (cycles < _lastCycles)
        {
            _nextEdge = cycles + (machine.CyclesPerSecond / FramesPerSecond * (ulong)profile.EntryFrames);
            _nextDetent = cycles;
        }
        _lastCycles = cycles;
        if (Target is { } target)
        {
            (_pendingSteps, _pendingRate) = (target - Position, TransitionsPerSecond);
        }
        else if (_pendingSteps == 0 && _movements.Count != 0)
        {
            (_pendingSteps, _pendingRate) = _movements.Dequeue();
        }
        if (_pendingSteps == 0 && profile.TransitionsPerDetent > 1)
        {
            TurnHeldHandle(machine, cycles);
        }
        int movement = _pendingSteps != 0 || profile.TransitionsPerDetent > 1 ? _pendingSteps : Direction;
        if (movement != 0 && cycles >= _nextEdge)
        {
            int step = movement > 0 ? 1 : -1;
            int rate = _pendingSteps != 0 ? _pendingRate : TransitionsPerSecond;
            if (profile.MaximumPosition is not { } maximum || (Position + step >= 0 && Position + step <= maximum))
            {
                Position += step;
                if (_pendingSteps != 0)
                {
                    _pendingSteps -= step;
                }
                _phase = (_phase + (step > 0 ? 1 : 3)) & 3;
                _nextEdge = cycles + (machine.CyclesPerSecond / (ulong)rate);
            }
            else
            {
                // The travel limit stops the handle: the rest of this movement is
                // lost, as a hand meets the stop, and the next one can start.
                _pendingSteps = 0;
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
    public void Reset(IAccessoryMachine machine)
    {
        Stop();
        _pendingSteps = 0;
        _nextDetent = machine.Cycles;
        Position = 0;
        _phase = 0;
        _nextEdge = machine.Cycles + (machine.CyclesPerSecond / FramesPerSecond * (ulong)profile.EntryFrames);
        _lastCycles = machine.Cycles;
        ApplyPins(machine);
    }

    private void ApplyPins(IAccessoryMachine machine)
    {
        for (int bit = 0; bit < 2; bit++)
        {
            profile.Pins[bit].Apply(machine, (profile.Phases[_phase] & (1 << bit)) != 0);
        }
    }

    /// <summary>An independent copy, movements under way included.</summary>
    internal RotaryInput Copy()
    {
        var copy = (RotaryInput)MemberwiseClone();
        copy._movements = new Queue<(int Steps, int Rate)>(_movements);
        return copy;
    }
}
