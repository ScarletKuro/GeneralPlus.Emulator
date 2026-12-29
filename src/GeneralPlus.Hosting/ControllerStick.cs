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
    private ControllerButton? _pushed;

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

    /// <summary>Move the stick and give the one side it is pushed to, for a push that can only have one.</summary>
    public ControllerButton? Push(double x, double y)
    {
        bool across = Math.Abs(x) >= Math.Abs(y);
        double distance = across ? Math.Abs(x) : Math.Abs(y);
        ControllerButton side = across
            ? x < 0 ? ControllerButton.Left : ControllerButton.Right
            : y < 0 ? ControllerButton.Up : ControllerButton.Down;
        if (distance < Release)
        {
            _pushed = null;
        }
        else if (distance >= Press && (_pushed is null || AreOpposite(side, _pushed.Value)))
        {
            // A quick push the other way may never be seen in the middle; one that only drifts
            // round stays the push it was.
            _pushed = side;
        }
        return _pushed;
    }

    private static bool AreOpposite(ControllerButton first, ControllerButton second)
    {
        return (first, second) is (ControllerButton.Left, ControllerButton.Right) or (ControllerButton.Right, ControllerButton.Left)
            or (ControllerButton.Up, ControllerButton.Down) or (ControllerButton.Down, ControllerButton.Up);
    }

    private static int Direction(double value, int held)
    {
        int side = Math.Sign(value);
        return Math.Abs(value) >= (side == held ? Release : Press) ? side : 0;
    }
}
