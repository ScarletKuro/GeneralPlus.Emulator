// SPDX-License-Identifier: GPL-2.0-or-later
using System.Numerics;

namespace GeneralPlus.Devices;

/// <summary>
/// Follows how the player holds the phone and turns it into how the device is held. The way
/// the phone leaned back when it was last straightened counts as the device's resting angle.
/// Vectors point along right, top and out of the screen.
/// </summary>
/// <param name="restDegrees">How far the top of the device leans back at rest; 90 lies flat, screen up.</param>
internal sealed class PhoneHold(int restDegrees)
{
    private const float Quarter = MathF.PI / 2;
    // How long the estimate of gravity takes to follow the accelerometer. The gyroscope carries
    // it through turns meanwhile, and a shake stays a movement.
    private const float SettlingSeconds = 0.4f;
    // A phone that lay on a table when it was straightened still has to lean both ways.
    private const float LargestHold = 75 * MathF.PI / 180;

    private Vector3 _gravity;
    private Vector3 _movement;
    private float _hold;
    private bool _started;

    /// <summary>Angular velocity in degrees per second.</summary>
    public Vector3 Rotation { get; private set; }

    private bool Flat => restDegrees == 90;

    public void Follow(PhoneMotion reading)
    {
        var acceleration = new Vector3(reading.Right, reading.Top, reading.Front) / 1000;
        Rotation = new Vector3(reading.AroundRight, reading.AroundTop, reading.AroundFront);
        if (!_started)
        {
            _started = true;
            _gravity = acceleration;
            Straighten();
        }
        else
        {
            // Gravity stays where it is while the phone turns under it.
            float seconds = Math.Clamp(reading.Milliseconds, 0, 1000) / 1000f;
            float speed = Rotation.Length();
            if (speed > 0)
            {
                var turn = Quaternion.CreateFromAxisAngle(Rotation / speed, -speed * MathF.PI / 180 * seconds);
                _gravity = Vector3.Transform(_gravity, turn);
            }
            _gravity = Vector3.Lerp(_gravity, acceleration, 1 - MathF.Exp(-seconds / SettlingSeconds));
        }
        _movement = acceleration - _gravity;
    }

    /// <summary>Takes the way the phone is held now for the device's resting angle.</summary>
    public void Straighten()
    {
        _hold = LeanBack(Up);
    }

    /// <summary>Which way is up for the device, one long.</summary>
    public Vector3 DeviceUp
    {
        get
        {
            Vector3 up = Up;
            if (Flat)
            {
                return Pitch(up);
            }
            // Only the lean back is corrected, and evenly between flat on the back and flat on
            // the face, so upside down is upside down however the phone was held.
            float hold = Math.Clamp(_hold, -LargestHold, LargestHold);
            float rest = restDegrees * MathF.PI / 180;
            float back = LeanBack(up);
            back = back >= hold
                ? rest + ((back - hold) * (Quarter - rest) / (Quarter - hold))
                : rest - ((hold - back) * (Quarter + rest) / (Quarter + hold));
            var side = new Vector2(up.X, up.Y);
            side = side.LengthSquared() > 1e-6f ? Vector2.Normalize(side) : Vector2.UnitY;
            side *= MathF.Cos(back);
            return new Vector3(side, MathF.Sin(back));
        }
    }

    /// <summary>What the device feels, in g: gravity and the movement of the hand.</summary>
    public Vector3 DeviceAcceleration => DeviceUp + (Flat ? Pitch(_movement) : _movement);

    /// <summary>The rotation the device feels, in degrees per second.</summary>
    public Vector3 DeviceRotation => Flat ? Pitch(Rotation) : Rotation;

    private Vector3 Up => _gravity.LengthSquared() > 1e-4f ? Vector3.Normalize(_gravity) : Vector3.UnitY;

    private static float LeanBack(Vector3 up) => MathF.Asin(Math.Clamp(up.Z, -1, 1));

    // A device that is waved lies in the hand with its screen up, while a phone is held at a
    // slant to see it: every movement turns by the difference.
    private Vector3 Pitch(Vector3 vector)
    {
        (float sine, float cosine) = MathF.SinCos(Quarter - _hold);
        return new Vector3(vector.X, (vector.Y * cosine) - (vector.Z * sine), (vector.Y * sine) + (vector.Z * cosine));
    }

    /// <summary>An independent copy, movements under way included.</summary>
    internal PhoneHold Copy() => (PhoneHold)MemberwiseClone();
}
