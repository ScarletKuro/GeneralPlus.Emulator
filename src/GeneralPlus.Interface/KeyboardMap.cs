// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Interface;

/// <summary>
/// Default keys by <c>KeyboardEvent.code</c>, matching the desktop's
/// bindings.json: Z, X, C and V for buttons A to D (V is the finger contact
/// on boards with one), arrows for directions and B for the microphone.
/// </summary>
internal static class KeyboardMap
{
    public const int FingerContact = 3;
    public const int FirstDirection = 4;
    public const int Microphone = 8;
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
        if (code == "KeyR" && controls.Definition.MotionContact is not null)
        {
            return MotionHold;
        }
        if (code == "KeyB" && controls.Definition.Microphone is not null)
        {
            return Microphone;
        }
        if (Directions.TryGetValue(code, out int direction))
        {
            // A rotary handle or lever turns with left and right only.
            bool leftRightOnly = controls.Definition.Rotary is not null || controls.Definition.Lever is not null;
            return controls.HasDirections && (!leftRightOnly || direction < FirstDirection + 2) ? direction : -1;
        }
        if (code == "KeyV" && controls.Definition.Finger is not null)
        {
            return FingerContact;
        }
        return Buttons.TryGetValue(code, out string? id) ? controls.ButtonIndex(id) : -1;
    }
}
