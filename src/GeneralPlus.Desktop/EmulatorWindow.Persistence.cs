// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;

namespace GeneralPlus.Desktop;

internal sealed partial class EmulatorWindow
{
    private void StartSession()
    {
        DesktopSaveLock? nextLock = new(_options.SavePath);
        string? cardMessage;
        try
        {
            PersistentSession session = LoadSelection(_options);
            bool restored = !_options.ColdBoot && RestoreSelection(session, _options);
            // A restored session names its card; the contents come from the library.
            cardMessage = _cards.ReconnectAsync(session.Machine).GetAwaiter().GetResult();
            if (restored && !ChooseOfflineTime(session, _options))
            {
                Close();
                return;
            }
            _session = session;
            _restored = restored;
            _saveLock = nextLock;
            nextLock = null;
        }
        finally
        {
            nextLock?.Dispose();
        }
        EnsureAudio();
        ShowRestoreWarning(_session!);
        if (cardMessage is not null)
        {
            MessageBox.Show(this, cardMessage, "Card", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        BeginSession();
        _timer.Start();
    }

    private bool RestoreSelection(PersistentSession session, DesktopOptions selection)
    {
        if (!session.RestoreSession())
        {
            return false;
        }
        HandheldControls controls = _profiles.Resolve(File.ReadAllBytes(selection.GamePath), selection.Controls);
        bool matches = controls.Definition.MatchesCheckpointHardware(session.Machine);
        if (!matches)
        {
            // A checkpoint captured with a different board cannot supply LCD
            // initialization that never ran. Preserve flash/RTC and boot again.
            session.Machine.Reset();
        }
        controls.ConfigureHardware(session.Machine);
        return matches;
    }

    private void EnsureAudio()
    {
        if (_audio is not null || _audioError is not null)
        {
            return;
        }
        try
        {
            _audio = new AudioPlayer(_options.Stereo);
            UpdateVolume();
        }
        catch (Exception exception)
        {
            _audioError = exception.Message;
        }
    }

    private void ShowRestoreWarning(PersistentSession session)
    {
        if (session.LastRestoreError is not null)
        {
            MessageBox.Show(this, "The running checkpoint could not be restored. Starting from the flash save.\n\n"
                + session.LastRestoreError, "Checkpoint", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    private void BeginSession()
    {
        ConfigureControls();
        if (!_commandRecordingStarted && _options.RecordPath is string recording)
        {
            _commandRecordingStarted = true;
            StartRecording(recording);
        }
        PrepareReplay();
        _initialFrame = Machine.Frames;
        _nextSave = Machine.Frames + 900;
        _presentedFrame = -1;
        _statusFrame = 0;
        _started = true;
        _savedOnClose = false;
        UpdateSessionControls();
        _display.Present(Machine.Pixels, Machine.PixelWidth, Machine.PixelHeight);
        UpdateStatus();
        _emulation.Start(_paused);
    }

    private bool ChooseOfflineTime(PersistentSession session, DesktopOptions options)
    {
        ulong? gap = session.OfflineSeconds(HostSeconds());
        bool advance = options.OfflineTime == "advance";
        if (options.OfflineTime == "ask")
        {
            string question = gap.HasValue
                ? $"You were away for {TimeSpan.FromSeconds(Math.Min(gap.Value, 3155760000UL)):g}.\n\nAdvance the game clock?\nYes: advance time. No: keep saved time. Cancel: exit."
                : "This save has no matching time-away record. Keep the saved clock for this launch?";
            DialogResult choice = MessageBox.Show(this, question, "Time while you were away",
                gap.HasValue ? MessageBoxButtons.YesNoCancel : MessageBoxButtons.OKCancel,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (choice == DialogResult.Cancel)
            {
                return false;
            }
            advance = gap.HasValue && choice == DialogResult.Yes;
        }
        if (advance && gap.HasValue)
        {
            session.Machine.AdvanceRtcSeconds(gap.Value);
        }
        return true;
    }

    private void SaveSession()
    {
        lock (_emulation.Gate)
        {
            SaveSessionCore();
        }
    }

    private void SaveSessionCore()
    {
        if (_replayReadOnly)
        {
            _nextSave = Machine.Frames + 900;
            return;
        }
        if (_options.SavePath is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_options.SavePath))!);
        }
        if (_session is not null)
        {
            _cards.SaveAsync(Machine).GetAwaiter().GetResult();
            _session.SaveSession(HostSeconds());
        }
        if (_session is null)
        {
            return;
        }
        _nextSave = Machine.Frames + 900;
    }

    private void SaveFromControl()
    {
        if (!_started)
        {
            return;
        }
        try
        {
            SaveSession();
            _status.Text = $"Saved at frame {Machine.Frames:N0}";
        }
        catch (Exception exception)
        {
            SetPaused(true);
            MessageBox.Show(this, exception.Message, "Save failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ColdBoot()
    {
        if (!_started)
        {
            return;
        }
        bool paused = _paused;
        SetPaused(true);
        if (MessageBox.Show(this, "Cold boot the firmware? This can return to date/time setup.", "Cold boot",
            MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK)
        {
            StopRecording();
            Machine.Reset();
            _controls.ConfigureHardware(Machine);
            // Checkpoint-less host models (sword, motion, encoder) restart with the firmware.
            _deviceInputs?.ResetHostModels();
            ReleaseInputs();
            _nextSave = 900;
            _display.Present(Machine.Pixels, Machine.PixelWidth, Machine.PixelHeight);
        }
        SetPaused(paused);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _timer.Stop();
        _emulation.SetPaused(true);
        if (_started)
        {
            try
            {
                StopRecording();
                SaveSession();
                _savedOnClose = _options.SavePath is not null && !_replayReadOnly;
                WriteDiagnostics();
            }
            catch (Exception exception)
            {
                DialogResult choice = MessageBox.Show(this, $"{exception.Message}\n\nExit without saving?",
                    "Save failed", MessageBoxButtons.YesNo, MessageBoxIcon.Error, MessageBoxDefaultButton.Button2);
                if (choice != DialogResult.Yes)
                {
                    e.Cancel = true;
                    SetPaused(true);
                    _timer.Start();
                }
                else
                {
                    ExitCode = 1;
                }
            }
        }
        base.OnFormClosing(e);
    }

    private static long HostSeconds()
    {
        return DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    }
}
