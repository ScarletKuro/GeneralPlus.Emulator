// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Desktop;

/// <summary>
/// Measures how fast the mouse turns the on-screen handle, counting only time
/// spent turning, as the browser handle does. Mouse events arrive every few
/// milliseconds while it moves, so a longer gap between two of them was spent
/// holding still and counts as at most <see cref="MaxEventGap"/>;
/// <see cref="MaxStepTime"/> bounds the time one movement can take, and with it
/// how far a turn resumed after holding still can lag behind the mouse.
/// </summary>
internal sealed class RotaryTurnTimer
{
    private const double MaxEventGap = 0.05;
    private const double MaxStepTime = 0.25;
    private double _lastEvent;
    private double _turning;

    /// <summary>The handle was grabbed at <paramref name="seconds"/>.</summary>
    public void Start(double seconds)
    {
        _lastEvent = seconds;
        _turning = 0;
    }

    /// <summary>A mouse event at <paramref name="seconds"/>; <paramref name="turned"/> when it moved the handle.</summary>
    public void Moved(double seconds, bool turned)
    {
        double gap = Math.Clamp(seconds - _lastEvent, 0, MaxEventGap);
        _lastEvent = seconds;
        if (turned)
        {
            _turning += gap;
        }
    }

    /// <summary>The speed, in transitions per second, of <paramref name="steps"/> made since the last movement.</summary>
    public int Speed(int steps)
    {
        double elapsed = Math.Clamp(_turning, 0.001, MaxStepTime);
        _turning = 0;
        return (int)Math.Clamp(Math.Round(Math.Abs(steps) / elapsed), 1, 48000);
    }
}
