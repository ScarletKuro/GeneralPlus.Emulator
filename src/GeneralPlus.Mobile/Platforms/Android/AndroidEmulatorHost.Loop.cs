// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using Android.Media;
using GeneralPlus.Devices;
using GeneralPlus.Interface;
using GeneralPlus.Mobile.Emulation;

namespace GeneralPlus.Mobile;

// The emulation thread: commands between frames, frame pacing and input.
internal sealed partial class AndroidEmulatorHost
{
    private void Post(Action command)
    {
        lock (_commands)
        {
            _commands.Enqueue(command);
        }
        _wake.Set();
    }

    private Task<T> RunAsync<T>(Func<T> command)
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
            if (_session is null || _paused || _stopped || _background)
            {
                if (_audio.PlayState == PlayState.Playing)
                {
                    _audio.Pause();
                }
                statistics.Restart();
                _wake.WaitOne(100);
                deadline = Stopwatch.GetTimestamp();
                continue;
            }
            if (_audio.PlayState != PlayState.Playing)
            {
                _audio.Play();
            }
            SyncLinkPort();
            ReportLinkStatistics();
            if (_linkPort is { AheadOfPeer: true } heldPort)
            {
                // Linked and ahead of the other device: hold this frame so both
                // run at the slower one's pace (see LinkPort.AheadOfPeer).
                heldPort.Poll();
                deadline += frameTicks;
                WaitForDeadline(ref deadline);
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
            QueueAudio(_session.Machine, _audio);
            Present(_session.Machine);
            if (statistics.Record(started, Stopwatch.GetTimestamp()) is { } second)
            {
                _events?.OnStats(second);
            }
            if (++_framesSinceSave >= FramesPerSave)
            {
                SaveSession();
            }

            deadline += frameTicks;
            WaitForDeadline(ref deadline);
        }
    }

    private void WaitForDeadline(ref double deadline)
    {
        double wait = (deadline - Stopwatch.GetTimestamp()) * 1000 / Stopwatch.Frequency;
        if (wait >= 1)
        {
            _wake.WaitOne((int)wait);
        }
        else if (wait < -2000.0 / FramesPerSecond)
        {
            // Fell well behind (a long frame or a pause): start over rather than race to catch up.
            deadline = Stopwatch.GetTimestamp();
        }
    }

    private void ApplyInputs(DeviceInputs deviceInputs)
    {
        int inputs;
        lock (_gate)
        {
            inputs = _inputs;
        }
        int changed = inputs ^ _appliedInputs;
        for (int input = 0; changed != 0; input++, changed >>= 1)
        {
            if ((changed & 1) != 0)
            {
                deviceInputs.SetSlot(input, (inputs & (1 << input)) != 0);
            }
        }
        _appliedInputs = inputs;
    }
}
