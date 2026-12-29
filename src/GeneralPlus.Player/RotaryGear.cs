// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Player;

/// <summary>
/// The gear behind the rotating handle, measured in sectors: takes the hand's movement, counts
/// whole clicks and says where the wheel is drawn. It always comes to rest on a click. The web
/// interface's rotary.js follows the same rules; change them together.
/// </summary>
internal sealed class RotaryGear
{
    // How close to the indicator a dot clicks in. Until the next one does, the wheel can be
    // turned back without having moved the game.
    private const double Catch = 0.3;
    // How far the wheel gives while a clicked-in dot is pulled at.
    private const double Give = 0.25;
    // The clicks are felt in full below the first speed and not at all above the second, in
    // sectors a second.
    private const double SlowSpeed = 2.5;
    private const double FastSpeed = 7;
    // Speed is measured over this long, so it falls to nothing when the hand holds still.
    private const double SpeedWindow = 120;
    // How quickly the wheel closes in on where it belongs, in milliseconds.
    private const double FollowTime = 14;
    private const double ClickTime = 45;
    private readonly Queue<(double Sectors, double Time)> _movements = new();
    private double _hand;

    /// <summary>The dot clicked in, counted clockwise from the start.</summary>
    public int Detent { get; private set; }

    /// <summary>Where the wheel is drawn.</summary>
    public double Shown { get; private set; }

    /// <summary>Whether a hand holds the wheel.</summary>
    public bool Held { get; private set; }

    /// <summary>Take hold of the wheel.</summary>
    public void Grab()
    {
        Held = true;
        _hand = Detent;
        _movements.Clear();
    }

    /// <summary>Turn the held wheel, at a time in milliseconds; returns the clicks this made.</summary>
    public int Turn(double sectors, double time)
    {
        _hand += sectors;
        _movements.Enqueue((sectors, time));
        int before = Detent;
        while (_hand >= Detent + 1 - Catch)
        {
            Detent++;
        }
        while (_hand <= Detent - 1 + Catch)
        {
            Detent--;
        }
        return Detent - before;
    }

    /// <summary>Let go: the wheel rolls on to the nearest dot. Returns the click that makes, if any.</summary>
    public int Release()
    {
        if (!Held)
        {
            return 0;
        }
        Held = false;
        int before = Detent;
        Detent = (int)Math.Floor(_hand + 0.5);
        return Detent - before;
    }

    /// <summary>Click round without the hand, for the keys.</summary>
    public void Click(int detents)
    {
        if (!Held)
        {
            Detent += detents;
        }
    }

    /// <summary>Move the drawn wheel on by <paramref name="elapsed"/> milliseconds; false once it has come to rest.</summary>
    public bool Advance(double elapsed, double time)
    {
        double grip = Held ? Grip(time) : 1;
        double away = _hand - Detent;
        double clicked = Math.Abs(away) < Catch ? Detent + (away * Give) : _hand;
        double target = Held ? _hand + ((clicked - _hand) * grip) : Detent;
        double pace = FollowTime + ((ClickTime - FollowTime) * grip);
        Shown += (target - Shown) * (1 - Math.Exp(-elapsed / pace));
        if (Held || Math.Abs(target - Shown) > 0.001)
        {
            return true;
        }
        Shown = target;
        return false;
    }

    private double Grip(double time)
    {
        while (_movements.TryPeek(out (double Sectors, double Time) oldest) && time - oldest.Time > SpeedWindow)
        {
            _movements.Dequeue();
        }
        double speed = Math.Abs(_movements.Sum(movement => movement.Sectors)) * 1000 / SpeedWindow;
        return Math.Clamp((FastSpeed - speed) / (FastSpeed - SlowSpeed), 0, 1);
    }
}
