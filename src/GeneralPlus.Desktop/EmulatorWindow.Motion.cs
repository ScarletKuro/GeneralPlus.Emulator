// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Desktop;

internal sealed partial class EmulatorWindow
{
    private MotionInput? _motion;
    private RotaryInput? _rotary;
    private readonly GameButton _shakeButton = new("Shake");
    private readonly GameButton _throwButton = new("Throw");

    private void InitializeMotionControls(FlowLayoutPanel buttons)
    {
        _shakeButton.Held += down =>
        {
            if (down)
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
        _motion = _deviceInputs?.Motion;
        _rotary = _deviceInputs?.Rotary;
        _shakeButton.Visible = _controls.HasMotion;
        _throwButton.Visible = _controls.HasMotion;
        _shakeButton.Text = $"Shake · {_bindings.Describe("motion.shake")}";
        _throwButton.Text = $"Throw · {_bindings.Describe("motion.throw")}";
        if (_session is null)
        {
            return;
        }
    }

    private void StartMotionGesture(bool throwing)
    {
        lock (_emulation.Gate)
        {
            if (_session is not null && !_paused)
            {
                _deviceInputs?.Apply(new InputCommand(throwing ? "motion.throw" : "motion.shake"));
            }
        }
    }
}
