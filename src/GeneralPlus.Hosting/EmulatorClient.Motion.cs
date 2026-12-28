// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Hosting;

// Which way up the player holds the device, how far it leans, and the keys for both.
public sealed partial class EmulatorClient
{
    private bool _tiltLeftHeld;
    private bool _tiltRightHeld;

    /// <summary>Whether the device is turned upside down, on boards played both ways up.</summary>
    public bool Flipped { get; private set; }

    /// <summary>Whether the player holds the phone itself upside down, so the picture is turned for them.</summary>
    public bool TurnedOver { get; private set; }

    /// <summary>Whether the device ends up upside down, by the button or by the phone.</summary>
    public bool UpsideDown => Flipped != TurnedOver;

    /// <summary>How far the device leans, from -100 (left) to 100 (right).</summary>
    public int Tilt { get; private set; }

    /// <summary>Turns the device upside down or back, which lets go of its buttons.</summary>
    public void Flip(bool flipped)
    {
        if (Controls is not { TurnsOver: true } || flipped == Flipped)
        {
            return;
        }
        ReleaseInputs();
        Flipped = flipped;
        _host.SendInput(new InputCommand(InputActions.MotionFlip, flipped ? 1 : 0));
        Changed?.Invoke();
    }

    /// <summary>Leans the device sideways, or turns its steering wheel, until told otherwise; the control draws that itself.</summary>
    public void SetTilt(int percent)
    {
        percent = Math.Clamp(percent, -MotionInput.MaximumTilt, MotionInput.MaximumTilt);
        if (Controls is not ({ Flip: not null } or { Steered: true }) || percent == Tilt)
        {
            return;
        }
        Tilt = percent;
        _host.SendInput(new InputCommand(InputActions.MotionTilt, percent));
    }

    private void HoldTiltKey(int direction, bool down)
    {
        if (direction < 0)
        {
            _tiltLeftHeld = down;
        }
        else
        {
            _tiltRightHeld = down;
        }
        SetTilt(((_tiltRightHeld ? 1 : 0) - (_tiltLeftHeld ? 1 : 0)) * MotionInput.MaximumTilt);
    }

    private void ReleaseTilt()
    {
        _tiltLeftHeld = false;
        _tiltRightHeld = false;
        SetTilt(0);
    }
}
