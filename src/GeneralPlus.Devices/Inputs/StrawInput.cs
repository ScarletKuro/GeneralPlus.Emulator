// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

/// <summary>
/// The sideways swing of a straw. A real one crosses the middle on its way to the other
/// side; pointers and keys can change sides at once, which firmware that only asks whether
/// the straw leans would not see as another stir. Each position is therefore held for
/// <see cref="Dwell(IAccessoryMachine)"/>, with the middle between two sides.
/// </summary>
/// <param name="profile">The contact signals.</param>
public sealed class StrawInput(StrawProfile profile)
{
    /// <summary>How long each position is presented, in machine time: long enough for a check every frame to see it.</summary>
    public static ulong Dwell(IAccessoryMachine machine) => machine.CyclesPerSecond / 20;

    // Two swings. Faster stirring drops its oldest swing instead of going on after the player stopped.
    private const int MaximumPending = 4;
    private const int Middle = -1;

    // Always takes turns between a side and the middle.
    private Queue<int> _pending = new();
    private bool[] _held = new bool[2];
    private int _requested = Middle;
    private ulong _next;

    /// <summary>Whether positions are waiting for their turn.</summary>
    internal bool Moving => _pending.Count != 0;

    /// <summary>Leans the straw to a side, 0 left or 1 right, or lets go of it. The side taken last wins.</summary>
    public void Lean(IAccessoryMachine machine, int side, bool down)
    {
        _held[side] = down;
        int position = down ? side : _held[1 - side] ? 1 - side : Middle;
        if (position == _requested)
        {
            return;
        }
        if (position != Middle && _requested != Middle)
        {
            _pending.Enqueue(Middle);
        }
        _pending.Enqueue(position);
        _requested = position;
        while (_pending.Count > MaximumPending)
        {
            _pending.Dequeue();
            _pending.Dequeue();
        }
        Sample(machine, machine.Cycles);
    }

    /// <summary>Machine time before which sampling changes nothing the machine can observe.</summary>
    internal ulong NextChange => _pending.Count != 0 ? _next : ulong.MaxValue;

    /// <summary>Moves on to the next position once the last has been shown long enough.</summary>
    public void Sample(IAccessoryMachine machine, ulong cycles)
    {
        if (_pending.Count != 0 && cycles >= _next)
        {
            Show(machine, _pending.Dequeue());
            _next = cycles + Dwell(machine);
        }
    }

    /// <summary>Lets the straw stand in the middle at once.</summary>
    public void Release(IInputPins machine)
    {
        _pending.Clear();
        Array.Clear(_held);
        _requested = Middle;
        _next = 0;
        Show(machine, Middle);
    }

    private void Show(IInputPins machine, int position)
    {
        Drive(machine, profile.Left, position == 0);
        Drive(machine, profile.Right, position == 1);
    }

    private static void Drive(IInputPins machine, InputSignal[] signals, bool active)
    {
        foreach (InputSignal signal in signals)
        {
            signal.Apply(machine, active);
        }
    }

    /// <summary>An independent copy, movements under way included.</summary>
    internal StrawInput Copy()
    {
        var copy = (StrawInput)MemberwiseClone();
        copy._pending = new Queue<int>(_pending);
        copy._held = [.. _held];
        return copy;
    }
}
