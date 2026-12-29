// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Devices;

// A sword: held upright by its hilt, swung to four sides, spun around and leaned to aim.
public sealed partial class MotionInput
{
    // A hand draws the blade back a little, swings it and stops it. Firmware looks for all three:
    // it takes a push without the drawing back for the end of the movement before it, and a stop
    // that lasts too long for a swing the other way.
    private const int DrawStrength = 1600;
    private const int SwingStrength = 2300;
    // Where each part ends, in 120ths of a second.
    private const int DrawnBack = 6;
    private const int Swept = 22;
    private const int Stopped = 29;

    private const int SpinStrength = 2200;
    // Whole turns, so that the spin has no jump where the count starts over.
    private const int SpinsInThreeSeconds = 10;
    // Slow enough to stop on a target.
    private const int AimDegreesPerSecond = 90;

    private bool _spinning;

    private bool Swung => lean?.AimButton is not null;

    /// <summary>Keeps spinning a sword, or stops.</summary>
    /// <param name="held">True to spin it.</param>
    /// <param name="machine">The machine whose time the movement follows.</param>
    public void Spin(bool held, IMotionMachine machine)
    {
        FollowClock(machine.Cycles);
        _spinning = held;
        _moving = true;
    }

    /// <summary>Aims a sword by leaning it: it stays where it is let go, and is straightened once it no longer aims.</summary>
    /// <param name="aiming">Whether the sword aims.</param>
    /// <param name="side">-1 to lean it to the left, 1 to the right, 0 to hold it still.</param>
    /// <param name="machine">The machine whose time the movement follows.</param>
    public void Aim(bool aiming, int side, IMotionMachine machine)
    {
        FollowClock(machine.Cycles);
        int target = !aiming ? 0 : side == 0 ? _side.At(machine.Cycles, machine.CyclesPerSecond) : side * LeanDegrees;
        _side.MoveTo(target, machine.Cycles, machine.CyclesPerSecond);
        _moving = true;
    }

    // To the player's right, and towards the player.
    private (int Across, int Towards) BladeAcceleration(ulong cycles, ulong elapsed, ulong second)
    {
        int push = (elapsed * 120 / second) switch
        {
            < DrawnBack => -DrawStrength,
            < Swept => SwingStrength,
            _ => -SwingStrength
        };
        switch (_gesture)
        {
            case MotionGesture.SwingLeft:
                return (-push, 0);
            case MotionGesture.SwingRight:
                return (push, 0);
            case MotionGesture.SwingUp:
                return (0, push);
            case MotionGesture.SwingDown:
                return (0, -push);
        }
        if (_gesture != MotionGesture.Shake && !_spinning)
        {
            return (0, 0);
        }
        ulong span = second * 3;
        double angle = 2 * Math.PI * SpinsInThreeSeconds * (cycles % span) / span;
        return ((int)(Math.Cos(angle) * SpinStrength), (int)(Math.Sin(angle) * SpinStrength));
    }
}
