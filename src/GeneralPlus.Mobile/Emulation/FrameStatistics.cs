// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using GeneralPlus.Interface;

namespace GeneralPlus.Mobile.Emulation;

/// <summary>
/// Frame times collected over each second of play, reported as the browser
/// host reports them: frame rate, mean and worst frame time, the worst gap
/// between frame starts, and garbage collections and allocation.
/// </summary>
internal sealed class FrameStatistics
{
    private long _secondStarted = -1;
    private long _lastStarted = -1;
    private int _frames;
    private double _total;
    private double _worst;
    private double _worstGap;
    private int _collectionsAtStart;
    private long _allocatedAtStart;

    /// <summary>Forgets the current second, after a pause or a new game.</summary>
    public void Restart()
    {
        _secondStarted = -1;
        _lastStarted = -1;
    }

    /// <summary>Records a frame by its start and end timestamps; returns the statistics once a second has passed.</summary>
    public EmulatorStats? Record(long started, long finished)
    {
        if (_secondStarted < 0)
        {
            _secondStarted = started;
            _frames = 0;
            _total = 0;
            _worst = 0;
            _worstGap = 0;
            _collectionsAtStart = GC.CollectionCount(0);
            _allocatedAtStart = GC.GetTotalAllocatedBytes();
        }
        if (_lastStarted >= 0)
        {
            _worstGap = Math.Max(_worstGap, Stopwatch.GetElapsedTime(_lastStarted, started).TotalMilliseconds);
        }
        _lastStarted = started;
        double milliseconds = Stopwatch.GetElapsedTime(started, finished).TotalMilliseconds;
        _frames++;
        _total += milliseconds;
        _worst = Math.Max(_worst, milliseconds);
        double seconds = Stopwatch.GetElapsedTime(_secondStarted, finished).TotalSeconds;
        if (seconds < 1)
        {
            return null;
        }
        var stats = new EmulatorStats(_frames / seconds, _total / _frames, _worst, _worstGap,
            GC.CollectionCount(0) - _collectionsAtStart, (GC.GetTotalAllocatedBytes() - _allocatedAtStart) / 1024.0 / seconds);
        _secondStarted = -1;
        return stats;
    }
}
