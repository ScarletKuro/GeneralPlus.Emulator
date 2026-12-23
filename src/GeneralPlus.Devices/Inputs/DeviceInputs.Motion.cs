// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

public sealed partial class DeviceInputs
{
    /// <summary>The motion sensor's gesture model, or null without a sensor.</summary>
    public MotionInput? Motion { get; }

    /// <summary>The hard button of a device that is played both ways up, or null.</summary>
    public HardButtonInput? HardButton { get; }

    // Upside down, the finger reaches the hard button and the side buttons have changed places.
    private bool Flipped => Motion is { Flipped: true };

    /// <summary>Starts a shake or throw gesture on the motion sensor.</summary>
    /// <param name="throwing">True for a throw, false for a shake.</param>
    public void Gesture(bool throwing)
    {
        Require(Motion is not null && (!throwing || _controls.CanThrow),
            throwing ? InputActions.MotionThrow : InputActions.MotionShake);
        Motion.Gesture(throwing, Accessories.Cycles);
        UpdateSampling();
    }

    /// <summary>Leans a device that is held upright sideways, as the player sees it.</summary>
    /// <param name="percent">-100 fully left to 100 fully right; 0 holds it straight.</param>
    public void SetTilt(int percent)
    {
        Require(Motion is not null && _controls.Flip is not null
            && percent is >= -MotionInput.MaximumTilt and <= MotionInput.MaximumTilt, InputActions.MotionTilt);
        Motion.SetTilt(percent, Accessories);
        UpdateSampling();
    }

    /// <summary>Turns the device upside down or back, which lets go of its buttons.</summary>
    /// <param name="flipped">True for upside down.</param>
    public void Flip(bool flipped)
    {
        Require(Motion is not null && _controls.Flip is not null, InputActions.MotionFlip);
        if (Motion.Flipped == flipped)
        {
            return;
        }
        _controls.Release(_pins);
        HardButton?.Stop(_pins);
        Motion.Flip(flipped, Accessories);
        UpdateSampling();
    }
}
