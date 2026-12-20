// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951xx;
using GeneralPlus.Core.External;

namespace GeneralPlus.Devices;

/// <summary>
/// Host tilt and gesture input translated into approximate acceleration and
/// rotation samples for the board's SH3001 motion sensor.
/// </summary>
public sealed class MotionInput
{
    private readonly bool[] _directions = new bool[4];
    private int _gesture;
    private ulong _start;
    private ulong _lastCycles;

    /// <summary>Holds or releases a tilt direction.</summary>
    /// <param name="direction">0 left, 1 right, 2 up, 3 down.</param>
    /// <param name="down">True while the tilt is held.</param>
    public void SetDirection(int direction, bool down)
    {
        _directions[direction] = down;
    }

    /// <summary>Starts a timed shake or throw sample sequence lasting 0.6 seconds of emulated time.</summary>
    /// <param name="throwing">True for a throw impulse, false for a side-to-side shake.</param>
    /// <param name="cycles">Current machine cycle count, marking the start of the gesture.</param>
    public void Gesture(bool throwing, ulong cycles)
    {
        _gesture = throwing ? 2 : 1;
        _start = cycles;
    }

    /// <summary>Cancels any gesture and releases every tilt direction.</summary>
    public void Stop()
    {
        _gesture = 0;
        Array.Clear(_directions);
    }

    /// <summary>
    /// Updates the motion sensor's acceleration and rotation for the current time;
    /// a cycle count that moved backwards, as after a reset, cancels input.
    /// </summary>
    /// <param name="machine">The emulated SoC; nothing happens when it has no motion sensor.</param>
    /// <param name="cycles">Current machine cycle count.</param>
    public void Sample(Gpl951xx machine, ulong cycles)
    {
        if (cycles < _lastCycles)
        {
            Stop();
        }
        _lastCycles = cycles;
        Sh3001? sensor = machine.MotionSensor;
        if (sensor is null)
        {
            return;
        }
        int x = (_directions[1] ? 1000 : 0) - (_directions[0] ? 1000 : 0);
        int y = (_directions[2] ? 1000 : 0) - (_directions[3] ? 1000 : 0);
        int z = x == 0 && y == 0 ? 1000 : 0;
        int rotation = 0;
        ulong elapsed = cycles >= _start ? cycles - _start : 0;
        if (_gesture != 0 && elapsed >= Gpl951xx.TimebaseHz * 3 / 5)
        {
            _gesture = 0;
        }
        if (_gesture == 1)
        {
            x = elapsed / (Gpl951xx.TimebaseHz / 12) % 2 == 0 ? 6000 : -6000;
            rotation = x > 0 ? 360 : -360;
        }
        else if (_gesture == 2)
        {
            bool impulse = elapsed >= Gpl951xx.TimebaseHz / 5 && elapsed < Gpl951xx.TimebaseHz * 2 / 5;
            y = impulse ? 8000 : 0;
            z = elapsed < Gpl951xx.TimebaseHz / 5 ? 0 : 1000;
            rotation = impulse ? 720 : 0;
        }
        sensor.SetAcceleration(x, y, z);
        sensor.SetRotation(rotation, 0, 0);
    }
}
