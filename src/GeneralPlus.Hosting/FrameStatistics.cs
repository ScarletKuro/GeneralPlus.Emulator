// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;

namespace GeneralPlus.Hosting;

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
        if (_lastStarted >= 0)
        {
            _worstGap = Math.Max(_worstGap, Stopwatch.GetElapsedTime(_lastStarted, started).TotalMilliseconds);
        }
        _lastStarted = started;
        EmulatorStats? stats = null;
        if (_secondStarted < 0)
        {
            Begin(started);
        }
        else if (Stopwatch.GetElapsedTime(_secondStarted, started) is { TotalSeconds: >= 1 } elapsed)
        {
            // From one frame's start to another's, so the rate counts whole frame periods.
            double seconds = elapsed.TotalSeconds;
            stats = new EmulatorStats(_frames / seconds, _total / _frames, _worst, _worstGap,
                GC.CollectionCount(0) - _collectionsAtStart, (GC.GetTotalAllocatedBytes() - _allocatedAtStart) / 1024.0 / seconds);
            Begin(started);
        }
        double milliseconds = Stopwatch.GetElapsedTime(started, finished).TotalMilliseconds;
        _frames++;
        _total += milliseconds;
        _worst = Math.Max(_worst, milliseconds);
        return stats;
    }

    private void Begin(long started)
    {
        _secondStarted = started;
        _frames = 0;
        _total = 0;
        _worst = 0;
        _worstGap = 0;
        _collectionsAtStart = GC.CollectionCount(0);
        _allocatedAtStart = GC.GetTotalAllocatedBytes();
    }
}
