// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Web.Emulation;

/// <summary>
/// Turns animation-frame timestamps into emulated frames at 30 per second.
/// </summary>
/// <remarks>
/// Displays refresh at 60 Hz or more, so most callbacks run zero or one
/// frame. A short stall is caught up a frame or two at a time; a longer one,
/// or a host too slow for full speed, slows emulation down instead of
/// queueing work it can never finish.
/// </remarks>
internal sealed class FramePacer
{
    private const double FramePeriod = 1000.0 / 30;
    private const int MaximumFramesPerCallback = 2;
    private const double MaximumLag = FramePeriod * 4;
    private double _due = double.NaN;

    public int FramesDue(double now)
    {
        if (double.IsNaN(_due))
        {
            _due = now;
        }
        int frames = 0;
        while (now >= _due && frames < MaximumFramesPerCallback)
        {
            frames++;
            _due += FramePeriod;
        }
        if (now - _due > MaximumLag)
        {
            _due = now;
        }
        return frames;
    }

    /// <summary>Start timing afresh, after a pause or a new game.</summary>
    public void Reset()
    {
        _due = double.NaN;
    }
}
