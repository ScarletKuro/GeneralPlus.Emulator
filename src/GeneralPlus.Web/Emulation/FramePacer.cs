// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Web.Emulation;

/// <summary>
/// Turns animation-frame timestamps into emulated frames at 30 per second.
/// </summary>
/// <remarks>
/// Displays refresh at 60 Hz or more, so a callback runs at most one frame:
/// after a slow frame, the next frames follow on the next refreshes instead
/// of running back to back, which would block input and drawing for two
/// frames and skip presenting the first. A longer stall, or a host too slow
/// for full speed, slows emulation down instead of queueing work it can
/// never finish.
/// </remarks>
internal sealed class FramePacer
{
    private const double FramePeriod = 1000.0 / 30;
    private const double MaximumLag = FramePeriod * 4;
    private double _due = double.NaN;

    /// <summary>Whether an emulated frame is due at this animation frame.</summary>
    public bool FrameDue(double now)
    {
        if (double.IsNaN(_due))
        {
            _due = now;
        }
        if (now - _due > MaximumLag)
        {
            _due = now;
        }
        if (now < _due)
        {
            return false;
        }
        _due += FramePeriod;
        return true;
    }

    /// <summary>Start timing afresh, after a pause or a new game.</summary>
    public void Reset()
    {
        _due = double.NaN;
    }
}
