// SPDX-License-Identifier: GPL-2.0-or-later
using System.Numerics;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

// The player's phone moves the device. A gesture or direction from the screen takes over while it lasts.
public sealed partial class MotionInput
{
    // How far up or down the top points, of 1, before the device counts as turned over or back.
    private const float TurnedOverShare = 0.5f;

    private static readonly LeanProfile UprightSides = new() { Right = "-x", Top = "y", Front = "-z" };
    private static readonly LeanProfile HeldSides = new() { Right = "y", Top = "z", Front = "x" };

    private readonly Mounting _phoneMounting = new(lean ?? (upright ? UprightSides : HeldSides));
    private PhoneHold? _phone;

    /// <summary>Whether the player holds the phone itself upside down, on a device that is played both ways up.</summary>
    public bool TurnedOver { get; private set; }

    private bool WavedInHand => !upright && _mounting is null;

    private bool MovedFromScreen => _gesture != MotionGesture.None || _spinning || _side.Target != 0 || _tilt.Target != 0 || _wheel != 0 || Array.IndexOf(_directions, true) >= 0;

    /// <summary>Moves the device as the phone moves, from now until <see cref="LetGoOfPhone"/>.</summary>
    /// <param name="reading">The phone's sensors.</param>
    /// <param name="machine">The machine whose sensor feels it.</param>
    public void FollowPhone(PhoneMotion reading, IMotionMachine machine)
    {
        FollowClock(machine.Cycles);
        _phone ??= new PhoneHold(WavedInHand ? FlatDegrees : RestDegrees);
        _phone.Follow(reading);
        if (!WavedInHand && !Steered && !Swung)
        {
            float top = _phone.DeviceUp.Y;
            TurnedOver = TurnedOver ? top < TurnedOverShare : top < -TurnedOverShare;
        }
        if (!MovedFromScreen && machine.MotionSensor is { } sensor)
        {
            SamplePhone(_phone, sensor);
        }
    }

    /// <summary>Takes the way the phone is held now for the device's resting position.</summary>
    public void StraightenPhone()
    {
        _phone?.Straighten();
    }

    /// <summary>Puts the device back in its resting position, moved from the screen only.</summary>
    public void LetGoOfPhone()
    {
        _phone = null;
        TurnedOver = false;
        _moving = true;
    }

    private void SamplePhone(PhoneHold phone, MotionSensor sensor)
    {
        Vector3 acceleration = phone.DeviceAcceleration * Gravity;
        Vector3 rotation = phone.DeviceRotation;
        if (Flipped)
        {
            // Turned over on the screen as well: half a turn in the player's hands.
            var half = new Vector3(-1, -1, 1);
            acceleration *= half;
            rotation *= half;
        }
        Span<int> axes = stackalloc int[3];
        _phoneMounting.Place(acceleration, axes);
        sensor.SetAcceleration(axes[0], axes[1], axes[2]);
        _phoneMounting.Place(rotation, axes);
        sensor.SetRotation(axes[0], axes[1], axes[2]);
    }
}
