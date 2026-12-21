// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Desktop;

internal sealed partial class EmulatorWindow
{
    private readonly EmulationLoop _emulation;
    private int _presentedFrame = -1;
    private int _statusFrame;

    private void RunEmulationFrame()
    {
        _playback?.BeforeFrame(_framesRun);
        Machine.RunFrame();
        _framesRun++;
        if (_recorder is not null)
        {
            // Inputs between frames change the machine state, so it is kept
            // at each frame boundary; flash, video and audio stay as the frame
            // left them and are only hashed when recording stops.
            _recordFrameState = _session!.SpiSession.Machine.CreateDiagnosticState();
            _recordStateFrame = _framesRun - _recordStart;
        }
        _audio?.Submit(Machine.Audio);
        if (Machine.Frames >= _nextSave)
        {
            SaveSession();
        }
        if (_options.FrameLimit.HasValue && _framesRun >= _options.FrameLimit.Value)
        {
            _emulation.SetPaused(true);
            PostFromEmulation(() =>
            {
                TickFrame();
                Close();
            });
        }
    }

    private void EmulationFailed(Exception exception)
    {
        PostFromEmulation(() =>
        {
            ExitCode = 1;
            SetPaused(true);
            MessageBox.Show(this, exception.Message, "Emulation stopped", MessageBoxButtons.OK, MessageBoxIcon.Error);
        });
    }

    private void PostFromEmulation(Action action)
    {
        try
        {
            if (!IsDisposed && !Disposing && IsHandleCreated)
            {
                BeginInvoke(action);
            }
        }
        catch (InvalidOperationException) when (IsDisposed || Disposing || !IsHandleCreated)
        {
            // Closing the window may destroy its handle between the check and post.
        }
    }
}
