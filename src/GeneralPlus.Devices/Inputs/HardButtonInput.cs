// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

/// <summary>
/// A finger pressing the hard button inside a device that is upside down. It arrives
/// before it presses and stays a moment after letting go, because firmware polls the
/// finger contact slowly and ignores a press it has not seen a finger for.
/// </summary>
/// <param name="profile">The contact and button signals.</param>
public sealed class HardButtonInput(FlipProfile profile)
{
    // The finger rests a quarter of a second before its first press takes effect.
    private const ulong ArrivalDivisor = 4;
    private bool _held;
    private bool _pressed;
    private ulong _arrival;
    private ulong _delay;
    private ulong _pressAt;
    private ulong _releaseAt;
    private ulong _lastCycles;

    /// <summary>Whether the finger is inside the device, where its movements follow the machine's time.</summary>
    internal bool Inside { get; private set; }

    /// <summary>
    /// Presses or lets go of the button. A press that waits for the finger to arrive
    /// ends equally later, so even a short tap reaches the device whole.
    /// </summary>
    /// <param name="machine">The machine whose pins change and whose time the finger follows.</param>
    /// <param name="down">True while the player holds the button.</param>
    public void Hold(IAccessoryMachine machine, bool down)
    {
        ulong now = machine.Cycles;
        if (Inside && now < _lastCycles)
        {
            Stop(machine);
        }
        if (down == _held)
        {
            return;
        }
        _held = down;
        if (down)
        {
            if (!Inside)
            {
                Inside = true;
                _lastCycles = now;
                _arrival = now + (machine.CyclesPerSecond / ArrivalDivisor);
                Drive(machine, profile.Contact, true);
            }
            _pressAt = Math.Max(now, _arrival);
            _delay = _pressAt - now;
        }
        else
        {
            _releaseAt = now + _delay;
        }
        Sample(machine, now);
    }

    /// <summary>Machine time before which sampling changes nothing the machine can observe.</summary>
    internal ulong NextChange
    {
        get
        {
            if (!Inside)
            {
                return ulong.MaxValue;
            }
            if (!_pressed && _lastCycles < _pressAt && (_held || _pressAt < _releaseAt))
            {
                return _pressAt;
            }
            // Once released, the press ends first, and the finger leaves a second later.
            return _held ? ulong.MaxValue : _releaseAt;
        }
    }

    /// <summary>Moves the finger on to the current time; a time that moved backwards takes it out.</summary>
    /// <param name="machine">The machine whose pins change.</param>
    /// <param name="cycles">Current machine cycle count.</param>
    public void Sample(IAccessoryMachine machine, ulong cycles)
    {
        if (!Inside)
        {
            return;
        }
        if (cycles < _lastCycles)
        {
            Stop(machine);
            return;
        }
        _lastCycles = cycles;
        bool pressed = cycles >= _pressAt && (_held || cycles < _releaseAt);
        if (pressed != _pressed)
        {
            _pressed = pressed;
            Drive(machine, profile.Press, pressed);
        }
        if (!_held && cycles >= _releaseAt + machine.CyclesPerSecond)
        {
            Stop(machine);
        }
    }

    /// <summary>Takes the finger out at once.</summary>
    /// <param name="machine">The machine whose pins change.</param>
    public void Stop(IInputPins machine)
    {
        _held = false;
        _pressed = false;
        Inside = false;
        Drive(machine, profile.Press, false);
        Drive(machine, profile.Contact, false);
    }

    private static void Drive(IInputPins machine, InputSignal[] signals, bool active)
    {
        foreach (InputSignal signal in signals)
        {
            signal.Apply(machine, active);
        }
    }

    /// <summary>An independent copy, movements under way included.</summary>
    internal HardButtonInput Copy() => (HardButtonInput)MemberwiseClone();
}
