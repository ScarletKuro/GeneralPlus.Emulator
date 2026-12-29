// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>
/// A device held in front of the player and leaned with the directions, rather than waved:
/// how it is held at rest and which way its motion sensor is mounted.
/// </summary>
/// <remarks>Each side names the sensor axis that points out of it: <c>x</c>, <c>y</c> or <c>z</c>, or <c>-x</c> for the axis's other end.</remarks>
public sealed class LeanProfile
{
    /// <summary>Sensor axis pointing out of the device's right side, as the player sees it.</summary>
    public string Right { get; init; } = "x";
    /// <summary>Sensor axis pointing out of the device's top.</summary>
    public string Top { get; init; } = "y";
    /// <summary>Sensor axis pointing out of the screen.</summary>
    public string Front { get; init; } = "z";
    /// <summary>How far the top leans back, away from the player, while the device is held at rest: 0–60 degrees.</summary>
    public int RestDegrees { get; init; }
    /// <summary>
    /// For a steering wheel, how far left and right turn it: 30–90 degrees. A wheel is only turned,
    /// so it is neither laid flat nor held upside down; null for a device that is.
    /// </summary>
    public int? WheelDegrees { get; init; }
    /// <summary>
    /// For a sword, which is held upright and swung: the button that aims with it. While it is held, left and right
    /// lean the sword; otherwise the directions are only buttons. Null for a device that is not swung.
    /// </summary>
    public string? AimButton { get; init; }
    /// <summary>Two buttons, one on each side, that firmware reads the other way round once the device is upside down; empty when none do.</summary>
    public string[] Swap { get; init; } = [];

    /// <summary>Checks the angles, and that the sides name three axes a real sensor can point that way.</summary>
    /// <exception cref="InvalidDataException">An angle or an axis is not valid.</exception>
    internal void Validate()
    {
        (int right, int rightSign) = Axis(Right);
        (int top, int topSign) = Axis(Top);
        (int front, int frontSign) = Axis(Front);
        // Right, top and front form a right-handed set, and so do a sensor's axes.
        bool inOrder = (right + 1) % 3 == top && (top + 1) % 3 == front;
        bool reversed = (right + 2) % 3 == top && (top + 2) % 3 == front;
        if (RestDegrees is < 0 or > 60 || rightSign * topSign * frontSign != (inOrder ? 1 : reversed ? -1 : 0))
        {
            throw new InvalidDataException("A leaned device needs a resting angle of 0–60 degrees and three sensor axes that fit one sensor.");
        }
        if (WheelDegrees is < 30 or > 90 || (WheelDegrees is not null && Swap is not { Length: 0 }))
        {
            throw new InvalidDataException("A steering wheel turns 30–90 degrees and swaps no buttons.");
        }
        if (AimButton is not null && (WheelDegrees is not null || RestDegrees != 0 || Swap is not { Length: 0 }))
        {
            throw new InvalidDataException("A sword that is swung rests upright, is no steering wheel and swaps no buttons.");
        }
    }

    /// <summary>The index and sign of the sensor axis a side names.</summary>
    /// <param name="side">An axis such as <c>x</c> or <c>-y</c>.</param>
    /// <exception cref="InvalidDataException">It names no axis.</exception>
    internal static (int Index, int Sign) Axis(string side)
    {
        return side switch
        {
            "x" => (0, 1),
            "y" => (1, 1),
            "z" => (2, 1),
            "-x" => (0, -1),
            "-y" => (1, -1),
            "-z" => (2, -1),
            _ => throw new InvalidDataException($"Unknown sensor axis '{side}'.")
        };
    }
}
