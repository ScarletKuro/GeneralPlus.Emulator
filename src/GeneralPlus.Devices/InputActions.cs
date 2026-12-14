// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

/// <summary>
/// Names of the device actions in <see cref="InputCommand"/>: what recordings
/// and scenarios store, and what <see cref="DeviceInputs.Apply"/> accepts.
/// </summary>
public static class InputActions
{
    /// <summary>Prefix of a profile button action, followed by the button id; held, 0 or 1.</summary>
    public const string ButtonPrefix = "button.";

    /// <summary>Prefix of a direction action, followed by left, right, up or down; held, 0 or 1.</summary>
    public const string DirectionPrefix = "direction.";

    /// <summary>The finger pad's contact; held, 0 or 1.</summary>
    public const string FingerContact = "finger.contact";
    /// <summary>Capacitive region 1–4, or zero to release.</summary>
    public const string TouchRegion = "touch.region";

    /// <summary>Sound at the profile's microphone level; held, 0 or 1.</summary>
    public const string Microphone = "microphone";

    /// <summary>A signed 16-bit microphone sample.</summary>
    public const string MicrophoneLevel = "microphone.level";

    /// <summary>Host movement intensity, zero to 1000.</summary>
    public const string MotionActivity = "motion.activity";

    /// <summary>Held continuous movement, zero or one.</summary>
    public const string MotionHold = "motion.hold";

    /// <summary>A shake gesture on the motion sensor; value 1.</summary>
    public const string MotionShake = "motion.shake";

    /// <summary>A throw gesture on the motion sensor; value 1.</summary>
    public const string MotionThrow = "motion.throw";

    /// <summary>Rotary encoder turning: -1, 0 or 1.</summary>
    public const string RotaryDirection = "rotary.direction";

    /// <summary>Rotary encoder edges per emulated second, from 1 to 48000.</summary>
    public const string RotarySpeed = "rotary.speed";

    /// <summary>A finite signed number of encoder edges from a pointer turning the handle.</summary>
    public const string RotaryTurn = "rotary.turn";

    /// <summary>The one-based sword identity for the next insertion.</summary>
    public const string SwordSelect = "sword.select";

    /// <summary>The sword's target insertion depth.</summary>
    public const string SwordDepth = "sword.depth";

    /// <summary>The sword fully inserted or withdrawn; held, 0 or 1.</summary>
    public const string SwordHold = "sword.hold";

    /// <summary>The zero-based accessory choice on the selector pins.</summary>
    public const string SelectorSelect = "selector.select";

    /// <summary>Release every held input; value 1.</summary>
    public const string Release = "release";

    /// <summary>Direction names by index: left, right, up, down, as in <see cref="HandheldControls.SetDirection"/>.</summary>
    public static IReadOnlyList<string> Directions { get; } = ["left", "right", "up", "down"];

    /// <summary>The action of a profile button, by its id.</summary>
    public static string Button(string id)
    {
        return ButtonPrefix + id;
    }

    /// <summary>The action of a direction, by index.</summary>
    public static string Direction(int direction)
    {
        return DirectionPrefix + Directions[direction];
    }

    /// <summary>
    /// The action of a <see cref="HandheldControls"/> input slot: 0 to 3 are
    /// buttons, with slot 3 the finger contact or sword on such boards; 4 to 7
    /// are directions; 8 is the microphone.
    /// </summary>
    /// <exception cref="FormatException">The board does not wire the slot.</exception>
    public static string ForSlot(HandheldControls controls, int slot)
    {
        return slot switch
        {
            3 when controls.Definition.Sword is not null => SwordHold,
            3 when controls.Definition.Finger is not null => FingerContact,
            8 when controls.Definition.Microphone is not null => Microphone,
            >= 4 and <= 7 => Direction(slot - 4),
            >= 0 and < 4 when slot < controls.ButtonCount => Button(controls.ButtonId(slot)),
            _ => throw new FormatException($"Input slot {slot} is not wired on {controls.Id}.")
        };
    }

    /// <summary>Whether the action holds an input down (value 1) or releases it (value 0).</summary>
    public static bool IsHeld(string action)
    {
        return action.StartsWith(ButtonPrefix, StringComparison.Ordinal)
            || action.StartsWith(DirectionPrefix, StringComparison.Ordinal)
            || action is FingerContact or Microphone or SwordHold or MotionHold;
    }

    /// <summary>Whether the action is a one-off event rather than a state, so repeating it is meaningful.</summary>
    public static bool IsImpulse(string action)
    {
        return action is MotionShake or MotionThrow or RotaryTurn or Release;
    }
}
