// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

/// <summary>
/// Preserves single-contact transitions when several pointer events arrive between
/// frames: each region is held for <see cref="Dwell(IAccessoryMachine)"/> so the controller's scan and
/// the firmware's debounce can see it.
/// </summary>
public sealed class TouchInput(TouchScreenProfile profile)
{
    /// <summary>How long each queued region is presented: six frames, in machine time.</summary>
    public static ulong Dwell(IAccessoryMachine machine) => machine.CyclesPerSecond / 5;

    // One gesture: a swipe across all three other regions, then the lift.
    // Faster input than the dwell allows drops its oldest changes instead of
    // building a backlog that keeps touching after the player has stopped; the
    // newest change always decides where the contact ends.
    private const int MaximumPending = 4;

    private Queue<int> _pending = new();
    private int _requested;
    private ulong _next;

    /// <summary>Queue region 1–4, or zero to lift the contact.</summary>
    public void SetRegion(IAccessoryMachine machine, int region)
    {
        if (region == _requested)
        {
            return;
        }
        _requested = region;
        _pending.Enqueue(region);
        while (_pending.Count > MaximumPending)
        {
            _pending.Dequeue();
        }
        Sample(machine, machine.Cycles);
    }

    /// <summary>Machine time before which sampling changes nothing the machine can observe.</summary>
    internal ulong NextChange => _pending.Count != 0 ? _next : ulong.MaxValue;

    /// <summary>Allow each region to pass the controller's scan filter and firmware debounce.</summary>
    public void Sample(IAccessoryMachine machine, ulong cycles)
    {
        if (_pending.Count != 0 && cycles >= _next)
        {
            int region = _pending.Dequeue();
            machine.CapacitiveTouchMask = region == 0 ? (ushort)0 : (ushort)(1 << profile.Channels[region - 1]);
            _next = cycles + Dwell(machine);
        }
    }

    /// <summary>Immediately lift the contact and discard queued movement.</summary>
    public void Release(IAccessoryMachine machine)
    {
        _pending.Clear();
        _requested = 0;
        _next = 0;
        machine.CapacitiveTouchMask = 0;
    }

    /// <summary>An independent copy, movements under way included.</summary>
    internal TouchInput Copy()
    {
        var copy = (TouchInput)MemberwiseClone();
        copy._pending = new Queue<int>(_pending);
        return copy;
    }
}
