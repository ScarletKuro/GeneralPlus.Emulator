// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Diagnostics;
using BootMode = GeneralPlus.Core.Hardware.BootMode;

namespace GeneralPlus.Desktop;

internal sealed partial class EmulatorWindow
{
    private DeviceInputs? _deviceInputs;
    private ScenarioPlayback? _playback;
    private ReplayScenario? _playbackScenario;
    private ScenarioRecorder? _recorder;
    private ReplayScenario? _recordScenario;
    private FrameFingerprint? _recordLastFrame;
    private string? _recordPath;
    private int _recordStart;
    private bool _commandRecordingStarted;
    private bool _replayReadOnly;

    private void PrepareReplay()
    {
        _playbackScenario = null;
        _playback = null;
        _replayReadOnly = false;
        if (_options.InputPath is not string path)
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
        _playbackScenario = scenario;
        _playback = new ScenarioPlayback(scenario, _deviceInputs!);
        _replayReadOnly = File.ReadAllText(path).TrimStart().StartsWith('{');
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
            // Start from neutral host-side sensor models, which are not part of machine checkpoints.
            ReleaseInputs();
            ConfigureControls();
            using (var file = new FileStream(save, FileMode.CreateNew, FileAccess.Write))
            {
                file.Write(_session!.CreateSaveContainer(0));
            }
            _recordScenario = new ReplayScenario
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
            _recordPath = full;
            _recordLastFrame = null;
            _recorder = new ScenarioRecorder(_recordScenario, () => _framesRun - _recordStart);
            _deviceInputs!.Applied = _recorder.Record;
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
            _deviceInputs!.Applied = null;
            if (_recordLastFrame is FrameFingerprint final)
            {
                _recordScenario!.Assertions.AddRange([
                    new(final.Frame, "machine", final.Machine), new(final.Frame, "video", final.Video),
                    new(final.Frame, "audio", final.Audio), new(final.Frame, "flash", final.Flash)
                ]);
                _recorder.Finish(_recordPath!, _framesRun - _recordStart);
            }
            _recorder = null;
            _recordScenario = null;
            _recordPath = null;
        }
    }
}
