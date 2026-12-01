// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;

namespace GeneralPlus.Desktop;

internal sealed class MotionInput
{
    private readonly bool[] _directions = new bool[4];
    private int _gesture;
    private ulong _start;
    private ulong _lastCycles;

    public void SetDirection(int direction, bool down)
    {
        _directions[direction] = down;
    }

    public void Gesture(bool throwing, ulong cycles)
    {
        _gesture = throwing ? 2 : 1;
        _start = cycles;
    }

    public void Stop()
    {
        _gesture = 0;
        Array.Clear(_directions);
    }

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
