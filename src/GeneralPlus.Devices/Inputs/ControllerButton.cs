// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json.Serialization;

namespace GeneralPlus.Devices;

/// <summary>
/// A game controller's buttons, in the order of the browsers' standard gamepad. The letters are
/// those of an Xbox controller and stand for the place: A is the lowest of the four.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<ControllerButton>))]
public enum ControllerButton
{
    /// <summary>The lowest of the four; confirms on most devices.</summary>
    A,

    /// <summary>The right one of the four.</summary>
    B,

    /// <summary>The left one of the four.</summary>
    X,

    /// <summary>The highest of the four.</summary>
    Y,

    /// <summary>The upper left shoulder button.</summary>
    LeftShoulder,

    /// <summary>The upper right shoulder button.</summary>
    RightShoulder,

    /// <summary>The lower left shoulder button.</summary>
    LeftTrigger,

    /// <summary>The lower right shoulder button.</summary>
    RightTrigger,

    /// <summary>The small button left of the middle, also called View, Create or minus.</summary>
    Select,

    /// <summary>The small button right of the middle, also called Menu, Options or plus.</summary>
    Start,

    /// <summary>The left stick, pressed.</summary>
    LeftStick,

    /// <summary>The right stick, pressed.</summary>
    RightStick,

    /// <summary>The direction pad's top.</summary>
    Up,

    /// <summary>The direction pad's bottom.</summary>
    Down,

    /// <summary>The direction pad's left.</summary>
    Left,

    /// <summary>The direction pad's right.</summary>
    Right
}
