// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.External;

namespace GeneralPlus.Devices;

/// <summary>
/// Host tilt and gesture input translated into approximate acceleration and
/// rotation samples for the board's motion sensor.
/// </summary>
/// <param name="upright">
/// Whether the device is held upright, facing the player, so gravity runs along
/// the sensor's Y axis; otherwise it lies flat with gravity along Z.
/// </param>
public sealed partial class MotionInput(bool upright)
{
    /// <summary>The largest tilt of an upright device, in percent of its range.</summary>
    public const int MaximumTilt = 100;

    // Sideways gravity at full tilt, about 37 degrees, which leaves the device clearly the same way up.
    private const int TiltRange = 600;
    private const int Gravity = 1000;

    private readonly bool[] _directions = new bool[4];
    private int _gesture;
    private ulong _start;
    private ulong _lastCycles;
    // Sideways gravity of an upright device, and which way up it is from Gravity to -Gravity.
    private Swing _tilt = new(0, TiltRange * 8);
    private Swing _turn = new(Gravity, Gravity * 6);
    private bool _moving = true;

    /// <summary>Whether an upright device is turned upside down.</summary>
    public bool Flipped { get; private set; }

    /// <summary>Whether the sensor still needs samples; an upright device that has come to rest needs none.</summary>
    internal bool Moving => !upright || _moving;

    /// <summary>Holds or releases a tilt direction of a device lying flat.</summary>
    /// <param name="direction">0 left, 1 right, 2 up, 3 down.</param>
    /// <param name="down">True while the tilt is held.</param>
    public void SetDirection(int direction, bool down)
    {
        _directions[direction] = down;
    }

    /// <summary>Leans an upright device sideways, as the player sees it.</summary>
    /// <param name="percent">-100 fully left to 100 fully right.</param>
    /// <param name="machine">The machine whose time the movement follows.</param>
    public void SetTilt(int percent, IAccessoryMachine machine)
    {
        FollowClock(machine.Cycles);
        int target = Math.Clamp(percent, -MaximumTilt, MaximumTilt) * TiltRange / MaximumTilt;
        _tilt.MoveTo(target, machine.Cycles, machine.CyclesPerSecond);
        _moving = true;
    }

    /// <summary>Turns an upright device upside down or back.</summary>
    /// <param name="flipped">True for upside down.</param>
    /// <param name="machine">The machine whose time the movement follows.</param>
    public void Flip(bool flipped, IAccessoryMachine machine)
    {
        FollowClock(machine.Cycles);
        Flipped = flipped;
        _turn.MoveTo(flipped ? -Gravity : Gravity, machine.Cycles, machine.CyclesPerSecond);
        _moving = true;
    }

    /// <summary>Starts a timed shake or throw sample sequence lasting 0.6 seconds of emulated time.</summary>
    /// <param name="throwing">True for a throw impulse, false for a side-to-side shake.</param>
    /// <param name="cycles">Current machine cycle count, marking the start of the gesture.</param>
    public void Gesture(bool throwing, ulong cycles)
    {
        FollowClock(cycles);
        _gesture = throwing ? 2 : 1;
        _start = cycles;
        _moving = true;
    }

    /// <summary>Cancels any gesture and releases every tilt; an upside-down device stays that way.</summary>
    public void Stop()
    {
        _gesture = 0;
        _tilt = new Swing(0, TiltRange * 8);
        _moving = true;
        Array.Clear(_directions);
    }

    /// <summary>Returns to rest the right way up, as after a cold boot or a restored save.</summary>
    public void Reset()
    {
        Stop();
        Flipped = false;
        _turn = new Swing(Gravity, Gravity * 6);
    }

    /// <summary>
    /// Updates the motion sensor's acceleration and rotation for the current time;
    /// a cycle count that moved backwards, as after a reset, cancels input.
    /// </summary>
    /// <param name="machine">The emulated SoC; nothing happens when it has no motion sensor.</param>
    /// <param name="cycles">Current machine cycle count.</param>
    public void Sample(IAccessoryMachine machine, ulong cycles)
    {
        FollowClock(cycles);
        MotionSensor? sensor = machine.MotionSensor;
        if (sensor is null)
        {
            return;
        }
        ulong second = machine.CyclesPerSecond;
        ulong elapsed = cycles >= _start ? cycles - _start : 0;
        if (_gesture != 0 && elapsed >= second * 3 / 5)
        {
            _gesture = 0;
        }
        if (upright)
        {
            SampleUpright(sensor, cycles, elapsed, second);
        }
        else
        {
            SampleFlat(sensor, elapsed, second);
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

    private void SampleFlat(MotionSensor sensor, ulong elapsed, ulong second)
    {
        int x = (_directions[1] ? 1000 : 0) - (_directions[0] ? 1000 : 0);
        int y = (_directions[2] ? 1000 : 0) - (_directions[3] ? 1000 : 0);
        int z = x == 0 && y == 0 ? 1000 : 0;
        int rotation = 0;
        if (_gesture == 1)
        {
            x = ShakeSide(elapsed, second) * 6000;
            rotation = x > 0 ? 360 : -360;
        }
        else if (_gesture == 2)
        {
            bool impulse = elapsed >= second / 5 && elapsed < second * 2 / 5;
            y = impulse ? 8000 : 0;
            z = elapsed < second / 5 ? 0 : 1000;
            rotation = impulse ? 720 : 0;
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
        _moving = _gesture != 0 || tilt != _tilt.Target || turn != _turn.Target;
        int x = _gesture == 1 ? ShakeSide(elapsed, second) * 2000 : tilt;
        int gravity = Root(Gravity * Gravity - tilt * tilt);
        int y = gravity * turn / Gravity;
        int z = gravity * Root(Gravity * Gravity - turn * turn) / Gravity;
        sensor.SetAcceleration(Flipped ? -x : x, y, z);
    }

    private static int ShakeSide(ulong elapsed, ulong second) => elapsed / (second / 12) % 2 == 0 ? 1 : -1;

    private static int Root(int square) => (int)Math.Sqrt(square);
}
