// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;

namespace GeneralPlus.Player;

/// <summary>
/// Tells swings from circles as a pointer moves over the sword pad: each flick is one swing, as
/// soon as it has a direction, and going round spins (swing.js in the web interface).
/// </summary>
internal sealed class SwordStroke(double width)
{
    // Parts of the pad's width: how far a flick goes, and how far the pointer moves before its way counts.
    private const double Swing = 0.16;
    private const double Step = 0.05;
    // Turning back this sharply starts another swing; anything rounder is a circle.
    private const double Reversal = Math.PI * 0.6;
    // How far round before it spins, and then before it spins on.
    private const double Circle = Math.PI * 1.5;
    private const double Onwards = Math.PI;

    private Point _from;
    private Point _last;
    private double? _way;
    private double _turned;
    private bool _swung;

    /// <summary>The pointer went down.</summary>
    public void Press(Point point)
    {
        _last = point;
        _way = null;
        StartStroke();
    }

    /// <summary>The pointer moved. Gives what that did to the sword, if anything.</summary>
    public SwordMove Move(Point point)
    {
        Vector moved = point - _last;
        if (moved.Length >= Step * width)
        {
            Turn(Math.Atan2(moved.Y, moved.X));
            _last = point;
        }
        if (Math.Abs(_turned) >= Circle)
        {
            _turned -= Math.Sign(_turned) * Onwards;
            return SwordMove.Spin;
        }
        // Small steps have no way of their own, but they are part of the stroke.
        Vector stroke = point - _from;
        if (_swung || stroke.Length < Swing * width)
        {
            return SwordMove.None;
        }
        _swung = true;
        if (Math.Abs(stroke.X) > Math.Abs(stroke.Y))
        {
            return stroke.X > 0 ? SwordMove.Right : SwordMove.Left;
        }
        return stroke.Y > 0 ? SwordMove.Down : SwordMove.Up;
    }

    private void Turn(double way)
    {
        if (_way is { } before)
        {
            double turn = Math.IEEERemainder(way - before, 2 * Math.PI);
            if (Math.Abs(turn) >= Reversal)
            {
                StartStroke();
            }
            else
            {
                _turned += turn;
            }
        }
        _way = way;
    }

    private void StartStroke()
    {
        _from = _last;
        _swung = false;
        _turned = 0;
    }
}
