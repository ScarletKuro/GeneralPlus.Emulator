// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Hosting;

/// <summary>
/// What a game controller's buttons do on a device. Each stands for a key of the
/// <see cref="KeyboardMap"/>, so that both drive the same controls.
/// </summary>
public sealed class ControllerMap
{
    /// <summary>Chooses the next accessory or sword; a keyboard has a digit for each instead.</summary>
    public const string NextAccessory = "NextAccessory";

    // A handheld console's buttons, by their letters.
    private static readonly ControllerButton[] Console = [ControllerButton.A, ControllerButton.B, ControllerButton.X, ControllerButton.Y];

    // Three buttons in a row, as most pocket devices have them: the middle one confirms.
    private static readonly ControllerButton[] Row = [ControllerButton.X, ControllerButton.A, ControllerButton.B, ControllerButton.Y];

    private readonly Dictionary<ControllerButton, string> _codes = [];

    private ControllerMap(HandheldControls device)
    {
        RubsWithStick = device.Finger is not null;
        OnlySteersWithStick = device.Steered;
        SwingsWithStick = device.Swung;
        AddButtons(device);
        if (device.Kind == ControlKind.TrainLevers)
        {
            Add(ControllerButton.LeftShoulder, "KeyW", device);
            Add(ControllerButton.LeftTrigger, "KeyS", device);
            Add(ControllerButton.RightShoulder, "ArrowUp", device);
            Add(ControllerButton.RightTrigger, "ArrowDown", device);
        }
        if (device.GearLever is not null)
        {
            // The left thumb is on the stick that steers.
            Add(ControllerButton.RightShoulder, "ArrowUp", device);
            Add(ControllerButton.LeftShoulder, "ArrowDown", device);
        }
        Add(ControllerButton.Left, "ArrowLeft", device);
        Add(ControllerButton.Right, "ArrowRight", device);
        Add(ControllerButton.Up, "ArrowUp", device);
        Add(ControllerButton.Down, "ArrowDown", device);
        // The finger, the sword's thrust or the hard button; devices with those have no fourth button.
        Add(ControllerButton.Y, "KeyV", device);
        // With a sword the right thumb is on the stick that swings it, so the finger beside it spins it.
        Add(device.Swung ? ControllerButton.RightShoulder : ControllerButton.LeftShoulder, "KeyR", device);
        Add(ControllerButton.RightShoulder, "KeyB", device);
        Add(ControllerButton.LeftTrigger, "KeyQ", device);
        Add(ControllerButton.RightTrigger, "KeyE", device);
        Add(ControllerButton.LeftTrigger, "KeyN", device);
        Add(ControllerButton.RightTrigger, "KeyJ", device);
        Add(ControllerButton.Select, "KeyH", device);
        if (device.TurnsOver)
        {
            _codes.TryAdd(ControllerButton.Select, "KeyF");
        }
        if (device.Selector is not null || device.Sword is not null)
        {
            _codes.TryAdd(ControllerButton.RightTrigger, NextAccessory);
        }
    }

    /// <summary>Whether the right stick puts the finger on the touchpad and rubs.</summary>
    public bool RubsWithStick { get; }

    /// <summary>Whether pushing the right stick swings a sword that way.</summary>
    public bool SwingsWithStick { get; }

    /// <summary>
    /// Whether the left stick only steers. A thumb that steers far also drifts down, which would
    /// pull the wheel; the D-pad does that.
    /// </summary>
    public bool OnlySteersWithStick { get; }

    /// <summary>What each used button stands for: a key's code or <see cref="NextAccessory"/>.</summary>
    public IReadOnlyDictionary<ControllerButton, string> Codes => _codes;

    /// <summary>The buttons of <paramref name="device"/>.</summary>
    public static ControllerMap For(HandheldControls device) => new(device);

    /// <summary>The key that swings the sword the way the right stick is pushed.</summary>
    public static string SwingCodeFor(ControllerButton side)
    {
        return side switch
        {
            ControllerButton.Left => "KeyA",
            ControllerButton.Right => "KeyD",
            ControllerButton.Up => "KeyW",
            _ => "KeyS"
        };
    }

    /// <summary>A short name for the button; the ones without letters go by their usual names.</summary>
    public static string NameFor(ControllerButton button)
    {
        return button switch
        {
            ControllerButton.LeftShoulder => "LB",
            ControllerButton.RightShoulder => "RB",
            ControllerButton.LeftTrigger => "LT",
            ControllerButton.RightTrigger => "RT",
            ControllerButton.Left => "D-pad ←",
            ControllerButton.Right => "D-pad →",
            ControllerButton.Up => "D-pad ↑",
            ControllerButton.Down => "D-pad ↓",
            _ => button.ToString()
        };
    }

    /// <summary>The names of the buttons that stand for any of <paramref name="codes"/>.</summary>
    public IReadOnlyList<string> NamesFor(IReadOnlyCollection<string> codes)
    {
        ControllerButton[] buttons = [.. _codes.Where(code => codes.Contains(code.Value)).Select(code => code.Key).Order()];
        bool pad = buttons.Length > 1 && buttons.All(button => button >= ControllerButton.Up);
        return pad ? ["D-pad"] : [.. buttons.Select(NameFor)];
    }

    private void AddButtons(HandheldControls device)
    {
        ControllerButton[] usual = (device.Kind == ControlKind.Joystick && !device.VerticalOnly) || device.Steered
            || device.Kind is ControlKind.TrainLevers or ControlKind.FootMat ? Console : Row;
        // A device with a single button uses it for everything.
        if (device.ButtonCount == 1)
        {
            usual = Console;
        }
        var others = new List<(ControllerButton Usual, string Code)>();
        for (int button = 0; button < device.ButtonCount; button++)
        {
            string id = device.ButtonId(button);
            if (KeyboardMap.CodeFor(id) is not { } code)
            {
                continue;
            }
            if (device.Definition.Controller.TryGetValue(id, out ControllerButton chosen))
            {
                _codes.Add(chosen, code);
                continue;
            }
            int place = device.ButtonCount == 1 ? 0 : code switch
            {
                "KeyZ" => 0,
                "KeyX" => 1,
                "KeyC" => 2,
                _ => 3
            };
            others.Add((usual[place], code));
        }
        // The profile may have given a button's usual place to another: then it takes a free one.
        var displaced = new List<string>();
        foreach ((ControllerButton place, string code) in others)
        {
            if (!_codes.TryAdd(place, code))
            {
                displaced.Add(code);
            }
        }
        foreach (string code in displaced)
        {
            _codes.Add(Console.First(button => !_codes.ContainsKey(button)), code);
        }
    }

    private void Add(ControllerButton button, string code, HandheldControls device)
    {
        if (!_codes.ContainsValue(code) && KeyboardMap.IsGameKey(code, device))
        {
            _codes.TryAdd(button, code);
        }
    }
}
