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

    private const int WheelPressPercent = 60;
    private const int WheelReleasePercent = 45;

    // The arrow button a turned steering wheel holds: -1 left, 1 right.
    private int _wheelSide;

    // Whether the button that aims with a sword is held.
    private bool _aiming;

    // Upside down, the finger reaches the hard button and the side buttons have changed places.
    private bool Flipped => Motion is { Flipped: true };

    // On a phone that is itself upside down the buttons really are on the other side, so only the finger's place changes.
    private bool UpsideDown => Motion is not null && Motion.Flipped != Motion.TurnedOver;

    /// <summary>Whether the player holds the phone upside down, so the picture has to be turned for them.</summary>
    public bool TurnedOver => Motion is { TurnedOver: true };

    /// <summary>Moves the device as the player's phone moves, until <see cref="InputActions.MotionPhone"/> ends it.</summary>
    /// <param name="reading">The phone's sensors.</param>
    public void FollowPhone(PhoneMotion reading)
    {
        Require(Motion is not null, "phone motion");
        bool turnedOver = Motion.TurnedOver;
        Motion.FollowPhone(reading, MotionBoard);
        ReleaseFingerWhenTurned(turnedOver);
    }

    /// <summary>Takes the way the phone is held now for the resting position, or stops following it.</summary>
    /// <param name="straighten">True to keep following it.</param>
    public void SetPhone(bool straighten)
    {
        Require(Motion is not null, InputActions.MotionPhone);
        if (straighten)
        {
            Motion.StraightenPhone();
            return;
        }
        bool turnedOver = Motion.TurnedOver;
        Motion.LetGoOfPhone();
        ReleaseFingerWhenTurned(turnedOver);
        UpdateSampling();
    }

    // The finger leaves the touchpad or the hard button, whichever it was on.
    private void ReleaseFingerWhenTurned(bool before)
    {
        if (HardButton is not null && TurnedOver != before)
        {
            _controls.Release(_pins);
            HardButton.Stop(_pins);
            UpdateSampling();
        }
    }

    /// <summary>Starts a gesture on the motion sensor.</summary>
    /// <param name="gesture">The movement; only a device that is moved in the hand can be thrown or jumped with, and only a sword is swung.</param>
    public void Gesture(MotionGesture gesture)
    {
        bool known = gesture == MotionGesture.Shake || (gesture >= MotionGesture.SwingLeft ? _controls.Swung : _controls.HandMoved);
        Require(Motion is not null && known, $"{gesture} gesture");
        Motion.Gesture(gesture, MotionBoard.Cycles);
        UpdateSampling();
    }

    /// <summary>Leans a device that is held upright sideways, as the player sees it.</summary>
    /// <param name="percent">-100 fully left to 100 fully right; 0 holds it straight.</param>
    public void SetTilt(int percent)
    {
        Require(Motion is not null && (_controls.Flip is not null || _controls.Steered)
            && percent is >= -MotionInput.MaximumTilt and <= MotionInput.MaximumTilt, InputActions.MotionTilt);
        Motion.SetTilt(percent, MotionBoard);
        if (_controls.Steered)
        {
            TurnWheel(percent);
        }
        UpdateSampling();
    }

    private void UpdateAim()
    {
        if (Motion is not null && _controls.Swung)
        {
            Motion.Aim(_aiming, (_directions[1] ? 1 : 0) - (_directions[0] ? 1 : 0), MotionBoard);
            UpdateSampling();
        }
    }

    // Turned far enough, the wheel presses its arrow buttons, which menus need; it lets go a
    // little later than it pressed, so a hand resting there does not press twice.
    private void TurnWheel(int percent)
    {
        int limit = _wheelSide == 0 ? WheelPressPercent : WheelReleasePercent;
        _wheelSide = percent <= -limit ? -1 : percent >= limit ? 1 : 0;
        UpdateWheelButtons();
    }

    private void UpdateWheelButtons()
    {
        _controls.SetDirection(_pins, 0, _directions[0] || _wheelSide < 0);
        _controls.SetDirection(_pins, 1, _directions[1] || _wheelSide > 0);
    }

    /// <summary>Turns the device upside down or back, which lets go of its buttons.</summary>
    /// <param name="flipped">True for upside down.</param>
    public void Flip(bool flipped)
    {
        Require(Motion is not null && _controls.TurnsOver, InputActions.MotionFlip);
        if (Motion.Flipped == flipped)
        {
            return;
        }
        _controls.Release(_pins);
        HardButton?.Stop(_pins);
        Motion.Flip(flipped, MotionBoard);
        UpdateSampling();
    }
}
