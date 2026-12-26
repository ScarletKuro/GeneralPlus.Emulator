// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using GeneralPlus.Devices;

namespace GeneralPlus.Hosting;

// The emulation thread: commands between frames, frame pacing and input.
public abstract partial class LocalEmulatorHost
{
    // How far a linked machine may fall behind and still catch up.
    private const double LinkCatchUpMilliseconds = 250;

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

    // No frame runs until a command changes this.
    [MemberNotNullWhen(false, nameof(_session))]
    private bool Resting => _session is null || _paused || _stopped || _background;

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
                _link.Restart();
                _audio?.Dispose();
                _audio = null;
                return;
            }
            ReportCardReader();
            if (Resting)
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
            _link.Sync(_session.Machine, _session.Controls.Link, ConnectedLink);
            ReportLinkStatistics();
            if (_link.Port is { AheadOfPeer: true } heldPort)
            {
                // Linked and ahead of the other device: hold this frame so both
                // run at the slower one's pace (see ILinkPort.AheadOfPeer).
                heldPort.Poll();
                deadline += frameTicks;
                continue;
            }
            long started = Stopwatch.GetTimestamp();
            try
            {
                ApplyInputs(_session.Inputs);
                _session.Machine.RunFrame();
                _session.Inputs.FinishFrame();
                _link.Port?.Poll();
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

    private void ReportCardReader()
    {
        bool on = _session?.Inputs.CardReaderOn ?? false;
        if (on != _cardReaderOn)
        {
            _cardReaderOn = on;
            _events?.OnCardReader(on);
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
        if (wait < (_link.Port is null ? -2000.0 / FramesPerSecond : -LinkCatchUpMilliseconds))
        {
            // Fell well behind (a long frame or a pause): start over rather than race to catch up.
            // A linked machine does catch up after waiting for the other device inside a frame.
            deadline = Stopwatch.GetTimestamp();
        }
        return false;
    }

    private void ApplyInputs(DeviceInputs deviceInputs)
    {
        IReadOnlyList<InputChange> changes;
        lock (_gate)
        {
            changes = _inputs.TakeFrame(Stopwatch.GetTimestamp());
        }
        foreach (InputChange change in changes)
        {
            deviceInputs.ScheduleSlot(change.Input, change.Down, change.Position);
        }
    }
}
