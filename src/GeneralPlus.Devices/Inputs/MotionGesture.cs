// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

/// <summary>A timed movement of the whole device.</summary>
public enum MotionGesture
{
    /// <summary>No gesture: the device rests or follows the directions.</summary>
    None,

    /// <summary>Shaken up and down a few times; a sword is spun around instead.</summary>
    Shake,

    /// <summary>Swung hard forwards, as in a throw.</summary>
    Throw,

    /// <summary>Carried by a jumping player: weightless in the air, then the landing.</summary>
    Jump,

    /// <summary>A sword swung to the left.</summary>
    SwingLeft,

    /// <summary>A sword swung to the right.</summary>
    SwingRight,

    /// <summary>A sword swung upwards, back over the player.</summary>
    SwingUp,

    /// <summary>A sword swung downwards, away from the player.</summary>
    SwingDown
}
