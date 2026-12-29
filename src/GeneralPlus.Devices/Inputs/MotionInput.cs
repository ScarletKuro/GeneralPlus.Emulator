// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.External;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

/// <summary>
/// Host tilt, hand movement and gestures translated into acceleration and
/// rotation samples for the board's motion sensor.
/// </summary>
/// <param name="upright">
/// Whether the device is held upright, facing the player, so gravity runs along the
/// sensor's Y axis; otherwise it is moved in the hand, screen up, with gravity along X.
/// </param>
/// <param name="lean">How a device that the directions lean is held and mounted; null for the others.</param>
public sealed partial class MotionInput(bool upright, LeanProfile? lean = null)
{
    /// <summary>The largest tilt of an upright device, in percent of its range.</summary>
    public const int MaximumTilt = 100;

    // Sideways gravity at full tilt, about 37 degrees, which leaves the device clearly the same way up.
    private const int TiltRange = 600;
    private const int Gravity = 1000;
    // How hard a hand speeds up and slows down in a movement, clearly less than in a throw.
    private const int HandMovement = 1300;

    private bool[] _directions = new bool[4];
    private Hand _hand;
    private MotionGesture _gesture;
    private ulong _start;
    private ulong _lastCycles;
    // Sideways gravity of an upright device, and which way up it is from Gravity to -Gravity.
    private Swing _tilt = new(0, TiltRange * 8);
    private Swing _turn = new(Gravity, Gravity * 6);
    private bool _moving = true;
    // How far a steering wheel is turned by hand, in percent.
    private int _wheel;

    /// <summary>Whether an upright or leaned device is turned upside down.</summary>
    public bool Flipped { get; private set; }

    /// <summary>Whether the sensor still needs samples; one that is held still needs none.</summary>
    internal bool Moving => (WavedInHand && _phone is null) || _moving;

    /// <summary>Holds the hand to one side of its movement, or lets it back to the middle; a device that is leaned leans that way instead.</summary>
    /// <remarks>An upright device leans with <see cref="SetTilt"/>; its directions are the finger on its touchpad. Those of a sword only aim it, with <see cref="Aim"/>.</remarks>
    /// <param name="direction">0 left, 1 right, 2 up, 3 down.</param>
    /// <param name="down">True while the hand is held there.</param>
    /// <param name="machine">The machine whose time the movement follows.</param>
    public void SetDirection(int direction, bool down, IMotionMachine machine)
    {
        if (upright || Swung)
        {
            return;
        }
        FollowClock(machine.Cycles);
        _directions[direction] = down;
        int side = HeldSide;
        int lift = (_directions[2] ? 1 : 0) - (_directions[3] ? 1 : 0);
        if (_mounting is not null)
        {
            Lean(side, lift, machine);
            return;
        }
        _hand.MoveTo(side, lift, machine.Cycles);
        _moving = true;
    }

    /// <summary>Leans an upright device sideways, as the player sees it, or turns a steering wheel.</summary>
    /// <remarks>A held direction turns the wheel all the way instead.</remarks>
    /// <param name="percent">-100 fully left to 100 fully right.</param>
    /// <param name="machine">The machine whose time the movement follows.</param>
    public void SetTilt(int percent, IMotionMachine machine)
    {
        FollowClock(machine.Cycles);
        percent = Math.Clamp(percent, -MaximumTilt, MaximumTilt);
        if (Steered)
        {
            _wheel = percent;
            Lean(HeldSide, 0, machine);
            return;
        }
        int target = percent * TiltRange / MaximumTilt;
        _tilt.MoveTo(target, machine.Cycles, machine.CyclesPerSecond);
        _moving = true;
    }

    /// <summary>Turns an upright or leaned device upside down or back.</summary>
    /// <param name="flipped">True for upside down.</param>
    /// <param name="machine">The machine whose time the movement follows.</param>
    public void Flip(bool flipped, IMotionMachine machine)
    {
        FollowClock(machine.Cycles);
        Flipped = flipped;
        if (_mounting is not null)
        {
            Lean(0, 0, machine);
            return;
        }
        _turn.MoveTo(flipped ? -Gravity : Gravity, machine.Cycles, machine.CyclesPerSecond);
        _moving = true;
    }

    /// <summary>Starts a timed movement, lasting 0.6 seconds of emulated time or, for a swing, about a quarter of a second.</summary>
    /// <param name="gesture">The movement; an upright device only knows the shake, from side to side.</param>
    /// <param name="cycles">Current machine cycle count, marking the start of the gesture.</param>
    public void Gesture(MotionGesture gesture, ulong cycles)
    {
        FollowClock(cycles);
        _gesture = gesture;
        _start = cycles;
        _moving = true;
    }

    /// <summary>Cancels any gesture and releases every direction; an upside-down device stays that way.</summary>
    public void Stop()
    {
        _gesture = MotionGesture.None;
        _wheel = 0;
        _spinning = false;
        _tilt = new Swing(0, TiltRange * 8);
        _moving = true;
        _hand = default;
        StraightenUp();
        Array.Clear(_directions);
    }

    /// <summary>Returns to rest the right way up, as after a cold boot or a restored save.</summary>
    public void Reset()
    {
        Flipped = false;
        Stop();
        _turn = new Swing(Gravity, Gravity * 6);
    }

    /// <summary>
    /// Updates the motion sensor's acceleration and rotation for the current time;
    /// a cycle count that moved backwards, as after a reset, cancels input.
    /// </summary>
    /// <param name="machine">The emulated SoC; nothing happens when it has no motion sensor.</param>
    /// <param name="cycles">Current machine cycle count.</param>
    public void Sample(IMotionMachine machine, ulong cycles)
    {
        FollowClock(cycles);
        MotionSensor? sensor = machine.MotionSensor;
        if (sensor is null)
        {
            return;
        }
        ulong second = machine.CyclesPerSecond;
        ulong elapsed = cycles >= _start ? cycles - _start : 0;
        if (_gesture != MotionGesture.None && elapsed >= GestureLength(_gesture, second))
        {
            _gesture = MotionGesture.None;
        }
        if (_phone is not null && !MovedFromScreen)
        {
            // Its next reading moves the device again.
            _moving = false;
            SamplePhone(_phone, sensor);
        }
        else if (_mounting is { } mounting)
        {
            SampleLeaned(mounting, sensor, cycles, elapsed, second);
        }
        else if (upright)
        {
            SampleUpright(sensor, cycles, elapsed, second);
        }
        else
        {
            SampleHeld(sensor, cycles, elapsed, second);
        }
    }

    // A settled device is not sampled, so a restarted clock may first show when the next
    // movement begins; what came before it ends here, and the new movement counts.
    private void FollowClock(ulong cycles)
    {
        if (cycles < _lastCycles)
        {
            Stop();
            _turn = new Swing(_turn.Target, Gravity * 6);
        }
        _lastCycles = cycles;
    }

    // The device is held with its screen up, so gravity acts through the screen, on X; Y points
    // to the player's right and Z away from them. Up and down also lead away from the player
    // and back, so one circle of the hand turns both upright and level.
    private void SampleHeld(MotionSensor sensor, ulong cycles, ulong elapsed, ulong second)
    {
        (int side, int lift) = _hand.AccelerationAt(cycles, second);
        int x = Gravity + (lift * HandMovement);
        int y = side * HandMovement;
        int z = lift * HandMovement / 2;
        int rotation = 0;
        switch (_gesture)
        {
            case MotionGesture.Shake:
                x = Gravity + (ShakeSide(elapsed, second) * HandMovement);
                break;
            case MotionGesture.Throw when elapsed < second / 10:
                z = 8 * Gravity;
                rotation = 720;
                break;
            case MotionGesture.Jump:
                // Pushing off, in the air, and landing.
                x = elapsed >= second / 10 && elapsed < second * 9 / 20 ? 0 : 2 * Gravity;
                y = 0;
                z = 0;
                break;
        }
        sensor.SetAcceleration(x, y, z);
        sensor.SetRotation(rotation, 0, 0);
    }

    // Upside down, the sensor's axes point the other way than the player sees. The
    // device turns over its top edge, so turning it does not feel like a sideways shake.
    private void SampleUpright(MotionSensor sensor, ulong cycles, ulong elapsed, ulong second)
    {
        int tilt = _tilt.At(cycles, second);
        int turn = _turn.At(cycles, second);
        _moving = _gesture != MotionGesture.None || tilt != _tilt.Target || turn != _turn.Target;
        int x = _gesture == MotionGesture.Shake ? ShakeSide(elapsed, second) * 2000 : tilt;
        int gravity = Root((Gravity * Gravity) - (tilt * tilt));
        int y = gravity * turn / Gravity;
        int z = gravity * Root((Gravity * Gravity) - (turn * turn)) / Gravity;
        sensor.SetAcceleration(Flipped ? -x : x, y, z);
    }

    private static ulong GestureLength(MotionGesture gesture, ulong second)
    {
        return gesture >= MotionGesture.SwingLeft ? second * Stopped / 120 : second * 3 / 5;
    }

    private int HeldSide => (_directions[1] ? 1 : 0) - (_directions[0] ? 1 : 0);

    private static int ShakeSide(ulong elapsed, ulong second) => elapsed / (second / 12) % 2 == 0 ? 1 : -1;

    private static int Root(int square) => (int)Math.Sqrt(square);

    /// <summary>An independent copy, movements under way included.</summary>
    internal MotionInput Copy()
    {
        var copy = (MotionInput)MemberwiseClone();
        copy._directions = [.. _directions];
        copy._phone = _phone?.Copy();
        return copy;
    }
}
