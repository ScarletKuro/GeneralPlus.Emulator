// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

/// <summary>
/// Names of the device actions in <see cref="InputCommand"/>: what
/// scenarios store, and what <see cref="DeviceInputs.Apply"/> accepts.
/// </summary>
public static class InputActions
{
    /// <summary>Prefix of a profile button action, followed by the button id; held, 0 or 1.</summary>
    public const string ButtonPrefix = "button.";

    /// <summary>Prefix of a direction action, followed by left, right, up or down; held, 0 or 1.</summary>
    public const string DirectionPrefix = "direction.";

    /// <summary>Swipes the card with the number given as the value through the barcode reader.</summary>
    public const string BarcodeSwipe = "barcode.swipe";

    /// <summary>Slashes the card with the number given as the value past the NFC reader.</summary>
    public const string NfcSlash = "nfc.slash";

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

    /// <summary>A jump with the device on the motion sensor; value 1.</summary>
    public const string MotionJump = "motion.jump";

    /// <summary>A sword swung to one side; value 0 left, 1 right, 2 up, 3 down.</summary>
    public const string MotionSwing = "motion.swing";

    /// <summary>Sideways tilt of a device held upright, as the player sees it, or how far a steering wheel is turned; value -100 (left) to 100 (right).</summary>
    public const string MotionTilt = "motion.tilt";

    /// <summary>Held input: turns the device upside down while 1.</summary>
    public const string MotionFlip = "motion.flip";

    /// <summary>While the host's own phone moves the device: 1 takes the way it is held now for straight, 0 stops following it.</summary>
    public const string MotionPhone = "motion.phone";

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

    /// <summary>How far the selected accessory is pushed in, from zero to its encoder's travel.</summary>
    public const string SelectorDepth = "selector.depth";

    /// <summary>Brake notch, from 0 (released) to 2 (full).</summary>
    public const string Brake = "lever.brake";

    /// <summary>Power notch, from 0 (off) to 2 (fast).</summary>
    public const string Power = "lever.power";

    /// <summary>The notch of the gear lever, counted from the top from 0.</summary>
    public const string Gear = "lever.gear";

    /// <summary>A jump on the spot on a foot mat; value 1.</summary>
    public const string MatJump = "mat.jump";

    /// <summary>A foot mat's key back to the main menu, pressed for a moment; value 1.</summary>
    public const string MatHome = "mat.home";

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

    /// <summary>Whether the action holds an input down (value 1) or releases it (value 0).</summary>
    public static bool IsHeld(string action)
    {
        return action.StartsWith(ButtonPrefix, StringComparison.Ordinal)
            || action.StartsWith(DirectionPrefix, StringComparison.Ordinal)
            || action is FingerContact or Microphone or SwordHold or MotionHold or MotionFlip;
    }
}
