// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

/// <summary>Converts movement intensity into timed contact pulses.</summary>
public sealed class MotionContactInput(MotionContactProfile profile)
{
    private int _activity;
    private bool _closed;
    private ulong _next;
    private ulong _lastCycles;

    /// <summary>Set intensity from zero (still) to 1000 (vigorous movement).</summary>
    public void SetActivity(IAccessoryMachine machine, int activity)
    {
        if (activity == 0)
        {
            Stop(machine);
            return;
        }
        if (_activity == 0)
        {
            _next = machine.Cycles;
        }
        _activity = activity;
        Sample(machine, machine.Cycles);
    }

    /// <summary>Machine time before which sampling changes nothing the machine can observe.</summary>
    internal ulong NextChange => _activity != 0 ? _next : ulong.MaxValue;

    /// <summary>Clock the contacts without changing game RAM or peripheral registers.</summary>
    public void Sample(IAccessoryMachine machine, ulong cycles)
    {
        if (cycles < _lastCycles)
        {
            Stop(machine);
        }
        _lastCycles = cycles;
        if (_activity == 0 || cycles < _next)
        {
            return;
        }
        _closed = !_closed;
        Apply(machine);
        _next = cycles + (machine.CyclesPerSecond * 1000 / (ulong)(2 * profile.PulsesPerSecond * _activity));
    }

    /// <summary>Stop movement and restore the detector's resting contact levels.</summary>
    public void Stop(IAccessoryMachine machine)
    {
        _activity = 0;
        _closed = false;
        _next = 0;
        Apply(machine);
    }

    private void Apply(IAccessoryMachine machine)
    {
        foreach (InputSignal signal in profile.Signals)
        {
            signal.Apply(machine, _closed);
        }
    }

    /// <summary>An independent copy, movements under way included.</summary>
    internal MotionContactInput Copy() => (MotionContactInput)MemberwiseClone();
}
