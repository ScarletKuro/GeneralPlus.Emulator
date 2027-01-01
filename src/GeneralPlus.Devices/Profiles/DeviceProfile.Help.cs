// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

public sealed partial class DeviceProfile
{
    /// <summary>Help for the player; empty texts leave their part out.</summary>
    public HelpProfile Help { get; init; } = new();

    /// <summary>The controls <see cref="HelpProfile.Controls"/> can describe: the buttons and what else the board has.</summary>
    public IEnumerable<string> HelpControls()
    {
        (string Name, bool Present)[] others =
        [
            ("directions", Directions.Count != 0 || Finger is not null || Lever is not null || Straw is not null
                || Rotary is not null || Motion is not null || FootMat is not null),
            ("brake", TrainLevers is not null),
            ("power", TrainLevers is not null),
            ("gear", GearLever is not null),
            ("touch", Finger is not null || TouchScreen is not null),
            ("microphone", Microphone is not null),
            ("shake", Motion is not null || MotionContact is not null),
            ("throw", Motion is not null && Flip is null && Lean is null),
            ("jump", (Motion is not null && Flip is null && Lean is null) || FootMat is not null),
            ("home", FootMat is not null),
            ("swing", Lean is { AimButton: not null }),
            ("tilt", Flip is not null),
            ("flip", Flip is not null || Lean is { WheelDegrees: null, AimButton: null }),
            ("press", Flip is not null),
            ("insert", Sword is not null),
            ("depth", Sword is not null || Selector?.Encoder is not null),
            ("identity", Sword is not null),
            ("accessory", Selector is not null),
            ("card", CardSlot is not null || BarcodeReader is not null || NfcReader is not null),
            ("link", Link is not null),
        ];
        return Buttons.Keys.Concat(others.Where(control => control.Present).Select(control => control.Name));
    }

    private void ValidateHelp()
    {
        if (Help is not { Start: not null, Linked: not null, Controls: not null, Tips: not null, Missing: not null }
            || Help.Controls.Values.Concat(Help.Tips).Concat(Help.Missing).Any(string.IsNullOrWhiteSpace))
        {
            throw new InvalidDataException("Help texts cannot be empty.");
        }
        if (Help.Linked.Length != 0 && Link is null)
        {
            throw new InvalidDataException("Help says what to do once linked, but this device has no link.");
        }
        if (Help.Controls.Keys.Except(HelpControls()).FirstOrDefault() is { } unknown)
        {
            throw new InvalidDataException($"Help describes '{unknown}', which this device does not have.");
        }
    }
}
