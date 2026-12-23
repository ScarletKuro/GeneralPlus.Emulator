// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Hosting;

/// <summary>
/// Default keys by <c>KeyboardEvent.code</c>: Z, X, C and V for buttons A to D (V is the finger contact
/// on boards with one), arrows for directions and B for the microphone.
/// </summary>
public static class KeyboardMap
{
    /// <summary>Input index of the finger contact.</summary>
    public const int FingerContact = 3;
    /// <summary>Input index of the first direction; left, right, up and down follow each other.</summary>
    public const int FirstDirection = 4;
    /// <summary>Input index of the microphone.</summary>
    public const int Microphone = 8;
    /// <summary>Input index of the motion contact.</summary>
    public const int MotionHold = 9;

    /// <summary>Holds the sword in, on boards with a sword; the slot of the finger contact on others.</summary>
    public const int SwordHold = 3;

    private static readonly Dictionary<string, string> Buttons = new(StringComparer.Ordinal)
    {
        ["KeyZ"] = "A",
        ["KeyX"] = "B",
        ["KeyC"] = "C",
        ["KeyV"] = "D"
    };

    // HandheldControls numbers directions left, right, up, down from button 4.
    private static readonly Dictionary<string, int> Directions = new(StringComparer.Ordinal)
    {
        ["ArrowLeft"] = FirstDirection,
        ["ArrowRight"] = FirstDirection + 1,
        ["ArrowUp"] = FirstDirection + 2,
        ["ArrowDown"] = FirstDirection + 3
    };

    /// <summary>What is printed on a key, such as <c>Z</c> or <c>←</c> for <c>KeyZ</c> and <c>ArrowLeft</c>.</summary>
    public static string NameFor(string code)
    {
        return code switch
        {
            "ArrowLeft" => "←",
            "ArrowRight" => "→",
            "ArrowUp" => "↑",
            "ArrowDown" => "↓",
            _ when code.StartsWith("Key", StringComparison.Ordinal) => code[3..],
            _ when code.StartsWith("Digit", StringComparison.Ordinal) => code[5..],
            _ => code
        };
    }

    /// <summary>The key shown for a button id, such as "Z" for A.</summary>
    public static string? KeyFor(string buttonId) => CodeFor(buttonId)?[3..];

    /// <summary>The key code of a button id, such as "KeyZ" for A.</summary>
    public static string? CodeFor(string buttonId)
    {
        foreach ((string code, string id) in Buttons)
        {
            if (id == buttonId)
            {
                return code;
            }
        }
        return null;
    }

    /// <summary>
    /// The key codes the game uses besides Space and M, so the page can keep
    /// them from scrolling or activating buttons without asking .NET.
    /// </summary>
    public static string[] GameKeys(HandheldControls controls)
    {
        return [.. Directions.Keys.Concat(Buttons.Keys).Concat(["KeyB", "KeyR", "KeyN"])
            .Concat(Enumerable.Range(0, 10).Select(digit => $"Digit{digit}")).Where(code => IsGameKey(code, controls))];
    }

    /// <summary>The HandheldControls input index of a key, or -1.</summary>
    public static int InputFor(string code, HandheldControls controls)
    {
        if (code == "KeyR" && controls.MotionContact is not null)
        {
            return MotionHold;
        }
        if (code == "KeyB" && controls.Microphone is not null)
        {
            return Microphone;
        }
        if (Directions.TryGetValue(code, out int direction))
        {
            return controls.HasDirection(direction - FirstDirection) ? direction : -1;
        }
        if (code == "KeyV" && controls.Finger is not null)
        {
            return FingerContact;
        }
        if (code == "KeyV" && controls.Sword is not null)
        {
            return SwordHold;
        }
        return Buttons.TryGetValue(code, out string? id) ? controls.ButtonIndex(id) : -1;
    }

    /// <summary>Whether a key drives the game: an input to hold, or a one-off action.</summary>
    public static bool IsGameKey(string code, HandheldControls controls)
    {
        return InputFor(code, controls) >= 0 || CommandFor(code, controls, 0) is not null || SlideFor(code, controls) != 0;
    }

    /// <summary>Which way a held key slides the accessory: 1 in, -1 out, 0 for other keys.</summary>
    public static int SlideFor(string code, HandheldControls controls)
    {
        return (controls.Selector?.Encoder, code) switch
        {
            (not null, "ArrowDown") => 1,
            (not null, "ArrowUp") => -1,
            _ => 0
        };
    }

    /// <summary>
    /// The action a key press starts, or null: a gesture, choosing a sword or stick by number,
    /// or moving the sword a step from <paramref name="swordDepth"/>.
    /// </summary>
    public static InputCommand? CommandFor(string code, HandheldControls controls, int swordDepth)
    {
        if (controls.Motion is not null && code is "KeyB" or "KeyN")
        {
            return new InputCommand(code == "KeyB" ? InputActions.MotionShake : InputActions.MotionThrow);
        }
        if (controls.Sword is not null && code is "ArrowUp" or "ArrowDown")
        {
            return new InputCommand(InputActions.SwordDepth, swordDepth + (code == "ArrowUp" ? 1 : -1));
        }
        if (!code.StartsWith("Digit", StringComparison.Ordinal))
        {
            return null;
        }
        int number = code[^1] - '0';
        if (controls.Sword is { } sword && number >= 1 && number <= sword.Identities.Length)
        {
            return new InputCommand(InputActions.SwordSelect, number);
        }
        return controls.Selector is { Encoder: not null } stick && number < stick.Choices.Length
            ? new InputCommand(InputActions.SelectorSelect, number) : null;
    }
}
