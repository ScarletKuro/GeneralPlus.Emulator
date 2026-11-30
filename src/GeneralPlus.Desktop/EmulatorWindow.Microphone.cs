// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Desktop;

internal sealed partial class EmulatorWindow
{
    private readonly GameButton _microphoneButton = new("Microphone");
    private int _microphoneSources;

    private void InitializeMicrophoneControl(FlowLayoutPanel buttons)
    {
        _microphoneButton.Visible = false;
        _microphoneButton.Held += down => SetMicrophoneInput(2, down);
        _sessionControls.Add(_microphoneButton);
        buttons.Controls.Add(_microphoneButton);
    }

    private void SetMicrophoneInput(int source, bool down)
    {
        lock (_emulation.Gate)
        {
            SetMicrophoneInputCore(source, down);
        }
    }

    private void SetMicrophoneInputCore(int source, bool down)
    {
        if (_session is null || !_controls.HasMicrophone)
        {
            return;
        }
        if (down)
        {
            _microphoneSources |= source;
        }
        else
        {
            _microphoneSources &= ~source;
        }
        // A manual signed ADC signal: hold for a blow/voice, release for silence,
        // or press briefly for a tap. Firmware performs its own level detection.
        Machine.MicrophoneSample = _microphoneSources != 0 ? _controls.Definition.Microphone!.Level!.Value : (short)0;
    }
}
