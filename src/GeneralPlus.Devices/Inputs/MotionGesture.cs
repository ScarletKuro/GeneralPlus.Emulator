// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

/// <summary>A timed movement of the whole device.</summary>
public enum MotionGesture
{
    /// <summary>No gesture: the device rests or follows the directions.</summary>
    None,

    /// <summary>Shaken up and down a few times.</summary>
    Shake,

    /// <summary>Swung hard forwards, as in a throw.</summary>
    Throw,

    /// <summary>Carried by a jumping player: weightless in the air, then the landing.</summary>
    Jump
}
