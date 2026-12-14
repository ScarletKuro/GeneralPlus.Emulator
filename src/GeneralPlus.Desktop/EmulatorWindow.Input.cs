// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Desktop;

internal sealed partial class EmulatorWindow
{
    private readonly Dictionary<Keys, List<string>> _heldKeyActions = new();

    private void SetInput(int button, int source, bool down)
    {
        lock (_emulation.Gate)
        {
            if (button == 8)
            {
                SetMicrophoneInput(source, down);
                return;
            }
            if (button is >= 4 and < 8)
            {
                SetDirection(button - 4, source, down);
                return;
            }
            if (_session is null || button < 0 || button >= _inputSources.Length)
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
            // Slot 3 beyond the buttons is the sword hold or the finger contact.
            bool fourthSlot = button == 3 && (_controls.Definition.Sword is not null || _controls.Definition.Finger is not null);
            if (button < _controls.ButtonCount || fourthSlot)
            {
                _deviceInputs?.SetSlot(button, _inputSources[button] != 0);
            }
        }
    }

    private void ReleaseInputs()
    {
        lock (_emulation.Gate)
        {
            _fingerPad.CancelGesture();
            _display.CancelTouch();
            _rotaryDial.CancelGesture();
            _leverDial.CancelGesture();
            _heldKeyActions.Clear();
            Array.Clear(_inputSources);
            Array.Clear(_directionSources);
            _microphoneSources = 0;
            _motionSources = 0;
            if (_session is not null)
            {
                _deviceInputs?.Release();
            }
        }
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        // Arrows are dialog-navigation keys in WinForms. Route mapped commands
        // before a focused toolbar button consumes them for focus navigation.
        if (!_menuActive && _bindings.Actions(keyData).Count != 0)
        {
            var input = new KeyEventArgs(keyData);
            OnKeyDown(input);
            if (input.SuppressKeyPress)
            {
                return true;
            }
        }
        return base.ProcessCmdKey(ref message, keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_menuActive)
        {
            return;
        }
        bool firstPress = _keysDown.Add(e.KeyCode);
        foreach (string action in _bindings.Actions(e.KeyData))
        {
            if (IsHeldAction(action))
            {
                if (firstPress)
                {
                    if (!_heldKeyActions.TryGetValue(e.KeyCode, out List<string>? held))
                    {
                        held = [];
                        _heldKeyActions.Add(e.KeyCode, held);
                    }
                    held.Add(action);
                    ApplyHeldAction(action, true);
                }
                e.SuppressKeyPress = true;
            }
            else if ((firstPress || action is "sword.increase" or "sword.decrease") && RunInputAction(action))
            {
                e.SuppressKeyPress = true;
            }
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        _keysDown.Remove(e.KeyCode);
        if (_heldKeyActions.Remove(e.KeyCode, out List<string>? actions))
        {
            foreach (string action in actions)
            {
                bool stillHeld = _heldKeyActions.Values.Any(held => held.Contains(action));
                ApplyHeldAction(action, stillHeld);
            }
            e.SuppressKeyPress = true;
        }
    }

    private bool IsHeldAction(string action)
    {
        if (_session is null)
        {
            return false;
        }
        if (action.StartsWith("button.", StringComparison.Ordinal))
        {
            return _controls.ButtonIndex(action[7..]) >= 0;
        }
        return (action == "finger.contact" && _controls.Definition.Finger is not null)
            || (action.StartsWith("direction.", StringComparison.Ordinal) && _controls.HasDirections)
            || (action == "sword.hold" && _controls.Definition.Sword is not null)
            || (action == "microphone" && _controls.Definition.Microphone is not null)
            || (action == "motion.hold" && _controls.Definition.MotionContact is not null);
    }

    private void ApplyHeldAction(string action, bool down)
    {
        if (action.StartsWith("button.", StringComparison.Ordinal))
        {
            SetInput(_controls.ButtonIndex(action[7..]), 1, down);
        }
        else if (action is "finger.contact" or "sword.hold")
        {
            SetInput(3, 1, down);
        }
        else if (action == "motion.hold")
        {
            SetMotionHold(1, down);
        }
        else if (action == "microphone")
        {
            SetMicrophoneInput(1, down);
        }
        else
        {
            int direction = Array.IndexOf(new[] { "direction.left", "direction.right", "direction.up", "direction.down" }, action);
            if (direction >= 0)
            {
                SetDirection(direction, 1, down);
            }
        }
    }

    private bool RunInputAction(string action)
    {
        if (action == "app.exit")
        {
            Close();
            return true;
        }
        if (action == "app.openRom")
        {
            OpenRom();
            return true;
        }
        if (_session is null)
        {
            return false;
        }
        if (action.StartsWith("sword.", StringComparison.Ordinal))
        {
            return HandleSwordAction(action);
        }
        if (_controls.Definition.Motion is not null && action is "motion.shake" or "motion.throw")
        {
            StartMotionGesture(action == "motion.throw");
            return true;
        }
        if (_controls.Definition.Selector is not null && action.StartsWith("selector.select.", StringComparison.Ordinal))
        {
            SelectAccessory(action[^1] - '0');
            return true;
        }
        switch (action)
        {
            case "app.pause":
                SetPaused(!_paused);
                return true;
            case "app.save":
                SaveFromControl();
                return true;
            case "app.coldBoot":
                ColdBoot();
                return true;
            case "app.mute":
                _mute.Checked = !_mute.Checked;
                return true;
            default:
                return false;
        }
    }
}
