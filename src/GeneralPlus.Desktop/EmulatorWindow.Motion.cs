// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Desktop;

internal sealed partial class EmulatorWindow
{
    private readonly GameButton _shakeButton = new("Shake");
    private readonly GameButton _throwButton = new("Throw");
    private int _motionSources;

    private void InitializeMotionControls(FlowLayoutPanel buttons)
    {
        _shakeButton.Held += down =>
        {
            if (_controls.HasMotionContact)
            {
                SetMotionHold(2, down);
            }
            else if (down)
            {
                StartMotionGesture(false);
            }
        };
        _throwButton.Held += down =>
        {
            if (down)
            {
                StartMotionGesture(true);
            }
        };
        buttons.Controls.AddRange([_shakeButton, _throwButton]);
        _sessionControls.AddRange([_shakeButton, _throwButton]);
    }

    private void ConfigureMotionControls()
    {
        _shakeButton.Visible = _controls.HasMotion || _controls.HasMotionContact;
        _throwButton.Visible = _controls.HasMotion;
        _shakeButton.Text = $"Shake · {_bindings.Describe(_controls.HasMotionContact ? "motion.hold" : "motion.shake")}";
        _throwButton.Text = $"Throw · {_bindings.Describe("motion.throw")}";
    }

    private void SetMotionHold(int source, bool down)
    {
        lock (_emulation.Gate)
        {
            if (_deviceInputs is null || !_controls.HasMotionContact)
            {
                return;
            }
            _motionSources = down ? _motionSources | source : _motionSources & ~source;
            _deviceInputs.SetMotionHold(_motionSources != 0);
        }
    }

    private void StartMotionGesture(bool throwing)
    {
        lock (_emulation.Gate)
        {
            if (_session is not null && !_paused)
            {
                _deviceInputs?.Gesture(throwing);
            }
        }
    }
}
