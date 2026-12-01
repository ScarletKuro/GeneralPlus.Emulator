// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;

namespace GeneralPlus.Desktop;

internal sealed class EmulationLoop : IDisposable
{
    private readonly Action _frame;
    private readonly Action<Exception> _failed;
    private readonly AutoResetEvent _changed = new(false);
    private readonly Thread _thread;
    private bool _started;
    private bool _paused = true;
    private bool _stopping;
    private double _deadline;
    private long _rateStarted;
    private int _rateFrames;

    public object Gate { get; } = new();
    public double FramesPerSecond { get; private set; }

    public EmulationLoop(Action frame, Action<Exception> failed)
    {
        _frame = frame;
        _failed = failed;
        _thread = new Thread(Run)
        {
            IsBackground = true,
            Name = "Emulation and audio"
        };
    }

    public void Start(bool paused)
    {
        lock (Gate)
        {
            SetPaused(paused);
            if (!_started)
            {
                _started = true;
                _thread.Start();
            }
        }
    }

    public void SetPaused(bool paused)
    {
        lock (Gate)
        {
            _paused = paused;
            _deadline = Stopwatch.GetTimestamp();
            _rateStarted = (long)_deadline;
            _rateFrames = 0;
            FramesPerSecond = 0;
            _changed.Set();
        }
    }

    private void Run()
    {
        double period = Stopwatch.Frequency / 30.0;
        while (true)
        {
            int wait = 8;
            try
            {
                lock (Gate)
                {
                    if (_stopping)
                    {
                        return;
                    }
                    if (!_paused)
                    {
                        long now = Stopwatch.GetTimestamp();
                        if (now >= _deadline)
                        {
                            _frame();
                            _deadline += period;
                            now = Stopwatch.GetTimestamp();
                            _rateFrames++;
                            long elapsed = now - _rateStarted;
                            if (elapsed >= Stopwatch.Frequency / 2)
                            {
                                FramesPerSecond = _rateFrames * (double)Stopwatch.Frequency / elapsed;
                                _rateStarted = now;
                                _rateFrames = 0;
                            }
                            if (now - _deadline > period * 3)
                            {
                                // Host stalls do not advance the emulated wall clock.
                                _deadline = now + period;
                            }
                        }
                        wait = Math.Clamp((int)((_deadline - now) * 1000 / Stopwatch.Frequency), 1, 8);
                    }
                }
            }
            catch (Exception exception)
            {
                SetPaused(true);
                _failed(exception);
            }
            _changed.WaitOne(wait);
        }
    }

    public void Dispose()
    {
        lock (Gate)
        {
            if (_stopping)
            {
                return;
            }
            _stopping = true;
            _changed.Set();
        }
        if (_started)
        {
            _thread.Join();
        }
        _changed.Dispose();
    }
}
