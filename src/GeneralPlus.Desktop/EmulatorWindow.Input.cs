// SPDX-License-Identifier: GPL-2.0-or-later

namespace GeneralPlus.Desktop;

internal sealed partial class EmulatorWindow
{
    private void SetInput(int button, int source, bool down)
    {
        lock (_emulation.Gate)
        {
            SetInputCore(button, source, down);
        }
    }

    private void SetInputCore(int button, int source, bool down)
    {
        if (button == 8)
        {
            SetMicrophoneInput(source, down);
            return;
        }
        if (button >= 4 && button < 8)
        {
            SetDirection(button - 4, source, down);
            return;
        }
        if (_session is null)
        {
            return;
        }
        if (down)
        {
            _inputSources[button] |= source;
        }
        else
        {
            _inputSources[button] &= ~source;
        }
        _controls.SetButton(Machine, button, _inputSources[button] != 0);
        if (_controls == HandheldControls.KenshiNoMichi && button == 3)
        {
            _sword.MoveTo(_inputSources[button] != 0 ? KenshiSwordInput.MaximumDepth : 0);
        }
    }

    private void ReleaseInputs()
    {
        lock (_emulation.Gate)
        {
            ReleaseInputsCore();
        }
    }

    private void ReleaseInputsCore()
    {
        _fingerPad.CancelGesture();
        Array.Clear(_inputSources);
        Array.Clear(_directionSources);
        _microphoneSources = 0;
        _sword.Stop();
        if (_session is null)
        {
            return;
        }
        _controls.Release(Machine);
        Machine.MicrophoneSample = 0;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_menuActive)
        {
            return;
        }
        if (_session is null)
        {
            if (e.KeyCode == Keys.Escape)
            {
                Close();
            }
            return;
        }
        if (e.KeyCode == Keys.B && _controls == HandheldControls.MonsterBall)
        {
            SetMicrophoneInput(1, true);
            e.SuppressKeyPress = true;
            return;
        }
        int direction = DirectionKey(e.KeyCode);
        if (HandleSwordKey(e.KeyCode))
        {
            e.SuppressKeyPress = true;
            return;
        }
        if (_controls.HasFinger && direction >= 0)
        {
            SetDirection(direction, 1, true);
            e.SuppressKeyPress = true;
            return;
        }
        Keys[] bindings = [Keys.Z, Keys.X, Keys.C, Keys.V];
        int button = Array.IndexOf(bindings, e.KeyCode);
        if (button >= 0)
        {
            SetInput(button, 1, true);
            e.SuppressKeyPress = true;
        }
        else if (_keysDown.Add(e.KeyCode))
        {
            if (e.KeyCode == Keys.Space)
            {
                SetPaused(!_paused);
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.F5)
            {
                ColdBoot();
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.M)
            {
                _mute.Checked = !_mute.Checked;
            }
            else if (e.Control && e.KeyCode == Keys.S)
            {
                SaveFromControl();
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                Close();
            }
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        _keysDown.Remove(e.KeyCode);
        if (e.KeyCode == Keys.B)
        {
            SetMicrophoneInput(1, false);
        }
        int direction = DirectionKey(e.KeyCode);
        if (direction >= 0)
        {
            SetDirection(direction, 1, false);
        }
        Keys[] bindings = [Keys.Z, Keys.X, Keys.C, Keys.V];
        int button = Array.IndexOf(bindings, e.KeyCode);
        if (button >= 0)
        {
            SetInput(button, 1, false);
            e.SuppressKeyPress = true;
        }
    }
}
