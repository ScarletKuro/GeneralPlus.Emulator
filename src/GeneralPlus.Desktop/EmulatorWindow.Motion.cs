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
        _motion = _controls.HasMotion ? new MotionInput() : null;
        _rotary = _controls.HasRotary ? new RotaryInput(_controls.Definition.Rotary!) : null;
        _shakeButton.Visible = _controls.HasMotion;
        _throwButton.Visible = _controls.HasMotion;
        _shakeButton.Text = $"Shake · {_bindings.Describe("motion.shake")}";
        _throwButton.Text = $"Throw · {_bindings.Describe("motion.throw")}";
        if (_session is null)
        {
            return;
        }
        MotionInput? motion = _motion;
        RotaryInput? rotary = _rotary;
        GeneralPlus.Core.Hardware.Gpl951xx machine = Machine;
        if (motion is not null)
        {
            machine.SampleInputs = cycles => motion.Sample(machine, cycles);
        }
        else if (rotary is not null)
        {
            machine.SampleInputs = cycles => rotary.Sample(machine, cycles);
        }
    }

    private void StartMotionGesture(bool throwing)
    {
        lock (_emulation.Gate)
        {
            if (_session is not null && !_paused)
            {
                _motion?.Gesture(throwing, Machine.Cycles);
            }
        }
    }
}
