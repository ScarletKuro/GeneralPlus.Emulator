// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using GeneralPlus.Diagnostics.Scenarios;
using GeneralPlus.Diagnostics.Traces;
using BootMode = GeneralPlus.Core.Chips.Gpl951.BootMode;
using GeneralPlus.Core.Chips.Gpl951;

namespace GeneralPlus.Desktop;

internal sealed partial class EmulatorWindow
{
    private DeviceInputs? _deviceInputs;
    private ScenarioPlayback? _playback;
    private ScenarioRecorder? _recorder;
    // Machine state after the last completed frame of the recording, and that frame.
    private byte[]? _recordFrameState;
    private int _recordStateFrame;
    private int _recordStart;
    private bool _commandRecordingStarted;
    private bool _replayReadOnly;

    private void PrepareReplay()
    {
        _playback = null;
        _replayReadOnly = false;
        if (_options.InputPath is not { } path || _deviceInputs is not { } inputs)
        {
            return;
        }
        ReplayScenario scenario = ScenarioFile.Read(path, _controls);
        if (scenario.InitialSave is not null && !_restored)
        {
            throw new InvalidDataException("Recorded playback requires its initial running checkpoint.");
        }
        TraceMetadata.Create(_options.GamePath, _options.BootMode == BootMode.Independent ? null : _options.BootPath,
            _options.SavePath is string save && File.Exists(save) ? save : null, _controls, path).Validate(scenario);
        _playback = new ScenarioPlayback(scenario, inputs);
        _replayReadOnly = !scenario.FromTextScript;
    }

    private void ChooseRecording()
    {
        if (_session is null)
        {
            return;
        }
        bool paused = _paused;
        SetPaused(true);
        try
        {
            using var dialog = new SaveFileDialog { Filter = "Replay scenario (*.json)|*.json", OverwritePrompt = false };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                StartRecording(dialog.FileName);
            }
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or InvalidOperationException)
        {
            MessageBox.Show(this, exception.Message, "Cannot record", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            SetPaused(paused);
        }
    }

    private void StartRecording(string path)
    {
        lock (_emulation.Gate)
        {
            StopRecording();
            if (_session is not { } session || _deviceInputs is not { } inputs)
            {
                throw new InvalidOperationException("Open a game before recording.");
            }
            if (!session.SupportsCheckpoints)
            {
                throw new InvalidOperationException("Recording requires a machine with checkpoint support.");
            }
            if (_playback is not null)
            {
                throw new InvalidOperationException("Finish replay playback before starting a new interactive recording.");
            }
            string full = Path.GetFullPath(path);
            string save = full + ".sav";
            if (File.Exists(full) || File.Exists(save))
            {
                throw new IOException("Choose a new recording filename; existing recordings and initial saves are preserved.");
            }
            // Checkpoints do not hold the host-side sword, motion and encoder
            // models, so they start neutral, as a replay's fresh ones do. The
            // game keeps its selector choice and sword identity: the recording
            // stores them as its first actions.
            ReleaseInputs();
            inputs.ResetHostModels();
            UpdateSwordControls();
            using (var file = new FileStream(save, FileMode.CreateNew, FileAccess.Write))
            {
                file.Write(session.CreateSaveContainer(0));
            }
            var scenario = new ReplayScenario
            {
                Name = Path.GetFileNameWithoutExtension(full),
                Profile = _controls.Id,
                RomSha256 = TraceMetadata.HashFile(_options.GamePath),
                BootMode = _options.BootMode == BootMode.Independent ? "independent" : "reference",
                BootSha256 = _options.BootMode == BootMode.Independent ? null : TraceMetadata.HashFile(_options.BootPath),
                ProfileSha256 = TraceMetadata.HashProfile(_controls),
                InitialSave = Path.GetFileName(save),
                SaveSha256 = TraceMetadata.HashFile(save)
            };
            _recordStart = _framesRun;
            _recordFrameState = null;
            _recorder = new ScenarioRecorder(scenario, full, () => _framesRun - _recordStart);
            foreach (InputCommand setup in inputs.SetupCommands())
            {
                _recorder.Record(setup);
            }
            inputs.Applied = _recorder.Record;
        }
    }

    private void StopRecording()
    {
        lock (_emulation.Gate)
        {
            if (_recorder is null)
            {
                return;
            }
            _deviceInputs?.Applied = null;
            if (_recordFrameState is byte[] state)
            {
                _recorder.Finish(_framesRun - _recordStart, FrameFingerprint.Capture(_session!.SpiSession.Machine, _recordStateFrame, state));
            }
            _recorder = null;
            _recordFrameState = null;
        }
    }
}
