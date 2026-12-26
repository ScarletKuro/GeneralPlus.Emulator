// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Hosting;

/// <summary>Turns a controller's stick into held directions.</summary>
internal sealed class ControllerStick
{
    // A direction is let go later than it is taken, or a stick held near the limit would flutter.
    private const double Press = 0.5;
    private const double Release = 0.35;

    private int _horizontal;
    private int _vertical;

    /// <summary>Move the stick and give the direction pad's buttons it stands for.</summary>
    public IEnumerable<ControllerButton> Move(double x, double y)
    {
        _horizontal = Direction(x, _horizontal);
        _vertical = Direction(y, _vertical);
        if (_horizontal != 0)
        {
            yield return _horizontal < 0 ? ControllerButton.Left : ControllerButton.Right;
        }
        if (_vertical != 0)
        {
            yield return _vertical < 0 ? ControllerButton.Up : ControllerButton.Down;
        }
    }

    private static int Direction(double value, int held)
    {
        int side = Math.Sign(value);
        return Math.Abs(value) >= (side == held ? Release : Press) ? side : 0;
    }
}
