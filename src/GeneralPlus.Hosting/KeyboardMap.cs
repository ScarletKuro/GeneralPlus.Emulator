// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Hosting;

/// <summary>
/// Default keys by <c>KeyboardEvent.code</c>, matching the desktop's
/// bindings.json: Z, X, C and V for buttons A to D (V is the finger contact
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

    /// <summary>The key shown for a button id, such as "Z" for A.</summary>
    public static string? KeyFor(string buttonId)
    {
        foreach ((string code, string id) in Buttons)
        {
            if (id == buttonId)
            {
                return code[3..];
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
        return [.. Directions.Keys.Concat(Buttons.Keys).Append("KeyB").Append("KeyR").Where(code => InputFor(code, controls) >= 0)];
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
        return Buttons.TryGetValue(code, out string? id) ? controls.ButtonIndex(id) : -1;
    }
}
