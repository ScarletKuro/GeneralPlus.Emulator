// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using GeneralPlus.Devices;

namespace GeneralPlus.Hosting;

// The emulation thread: commands between frames, frame pacing and input.
public abstract partial class LocalEmulatorHost
{
    /// <summary>Run a command on the emulation thread before the next frame.</summary>
    protected void Post(Action command)
    {
        lock (_commands)
        {
            _commands.Enqueue(command);
        }
        _wake.Set();
    }

    /// <summary>Run a command on the emulation thread and return its result or exception.</summary>
    protected Task<T> RunAsync<T>(Func<T> command)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(() =>
        {
            try
            {
                completion.SetResult(command());
            }
            catch (Exception exception)
            {
                completion.SetException(exception);
            }
        });
        return completion.Task;
    }

    private void RunCommands()
    {
        while (true)
        {
            Action? command;
            lock (_commands)
            {
                if (!_commands.TryDequeue(out command))
                {
                    return;
                }
            }
            command();
        }
    }

    private void Run()
    {
        _audio = CreateAudio();
        var statistics = new FrameStatistics();
        double frameTicks = Stopwatch.Frequency / (double)FramesPerSecond;
        double deadline = Stopwatch.GetTimestamp();
        while (true)
        {
            RunCommands();
            if (_closing)
            {
                RestartLinkPort();
                _audio?.Dispose();
                _audio = null;
                return;
            }
            if (_session is null || _paused || _stopped || _background)
            {
                SetPlaying(false);
                statistics.Restart();
                _wake.WaitOne(100);
                deadline = Stopwatch.GetTimestamp();
                continue;
            }
            SetPlaying(true);
            if (WaitForDeadline(ref deadline))
            {
                continue;
            }
            SyncLinkPort();
            ReportLinkStatistics();
            if (_linkPort is { AheadOfPeer: true } heldPort)
            {
                // Linked and ahead of the other device: hold this frame so both
                // run at the slower one's pace (see LinkPort.AheadOfPeer).
                heldPort.Poll();
                deadline += frameTicks;
                continue;
            }
            long started = Stopwatch.GetTimestamp();
            try
            {
                ApplyInputs(_session.Inputs);
                _session.Machine.RunFrame();
                _linkPort?.Poll();
            }
            catch (Exception exception)
            {
                // An emulation fault stops the session; the interface shows the reason.
                _stopped = true;
                _events?.OnStopped(exception.Message);
                continue;
            }
            QueueAudio(_session.Machine);
            Present(_session.Machine);
            if (statistics.Record(started, Stopwatch.GetTimestamp()) is { } second)
            {
                _events?.OnStats(second);
            }
            RunAutosave(_session);

            deadline += frameTicks;
        }
    }

    // Waits for the next frame's time or a command, whichever is first; false once the
    // frame is due. A command must not bring the frame forward.
    private bool WaitForDeadline(ref double deadline)
    {
        double wait = (deadline - Stopwatch.GetTimestamp()) * 1000 / Stopwatch.Frequency;
        if (wait >= 1)
        {
            _wake.WaitOne((int)wait);
            return true;
        }
        if (wait < -2000.0 / FramesPerSecond)
        {
            // Fell well behind (a long frame or a pause): start over rather than race to catch up.
            deadline = Stopwatch.GetTimestamp();
        }
        return false;
    }

    private void ApplyInputs(DeviceInputs deviceInputs)
    {
        uint inputs;
        lock (_gate)
        {
            inputs = _inputs.TakeFrameState();
        }
        uint changed = inputs ^ _appliedInputs;
        for (int input = 0; changed != 0; input++, changed >>= 1)
        {
            if ((changed & 1) != 0)
            {
                deviceInputs.SetSlot(input, (inputs & (1u << input)) != 0);
            }
        }
        _appliedInputs = inputs;
    }
}
