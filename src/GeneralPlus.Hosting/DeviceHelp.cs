// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Hosting;

/// <summary>The help dialog's contents: the profile's texts with the controls the device has.</summary>
public sealed class DeviceHelp
{
    private readonly HandheldControls _device;
    private readonly ControllerMap _controller;
    private readonly HelpProfile _texts;
    private readonly List<HelpControl> _controls = [];

    private DeviceHelp(HandheldControls device, bool canLink)
    {
        _device = device;
        _controller = ControllerMap.For(device);
        _texts = device.Definition.Help;
        Missing = _texts.Missing;
        AddDirections();
        for (int button = 0; button < device.ButtonCount; button++)
        {
            string id = device.ButtonId(button);
            string label = device.ButtonLabel(button);
            string symbol = device.ButtonSymbol(button);
            Add(id, symbol == id || symbol == label ? label : $"{symbol}  {label}", "", KeyboardMap.CodeFor(id));
        }
        AddAccessories();
        if (device.Link is null)
        {
            return;
        }
        if (canLink)
        {
            Add("link", "Link", "Connects two players with the link button at the top; then both start the game's own link.");
        }
        else
        {
            Missing = [.. Missing, "Linking two devices works in the desktop and Android apps, but not for this device in this browser."];
        }
    }

    /// <summary>The device's name.</summary>
    public string Name => _device.Name;

    /// <summary>How to start; may be empty.</summary>
    public string Start => _texts.Start;

    /// <summary>The device's controls, in the order they are shown.</summary>
    public IReadOnlyList<HelpControl> Controls => _controls;

    /// <summary>Further advice.</summary>
    public IReadOnlyList<string> Tips => _texts.Tips;

    /// <summary>What the emulator, or this frontend, does not do.</summary>
    public IReadOnlyList<string> Missing { get; }

    /// <summary>Help for <paramref name="device"/> on a frontend that can link devices or cannot.</summary>
    public static DeviceHelp For(HandheldControls device, bool canLink) => new(device, canLink);

    private void AddDirections()
    {
        if (_device.Kind == ControlKind.TrainLevers)
        {
            Add("brake", "Brake", "Pull down to brake.", "KeyW", "KeyS");
            Add("power", "Power", "Pull down to accelerate.", "ArrowUp", "ArrowDown");
        }
        if (_device.HasDirections)
        {
            AddDirectionKeys();
        }
        if (_device.GearLever is { } lever)
        {
            Add("gear", "Gear lever", $"Changes between {string.Join(", ", lever.Notches.Select(notch => notch.Name))} and stays there.", "ArrowUp", "ArrowDown");
        }
    }

    private void AddDirectionKeys()
    {
        string[] keys = KeyboardMap.DirectionKeys(_device);
        (string name, string usual) = _device.Kind switch
        {
            ControlKind.Lever => ("Lever", "Drag it and hold; it springs back when released."),
            ControlKind.Straw => ("Straw", "Drag it from side to side to stir, and down to push."),
            ControlKind.Rotary => ("Handle", "Drag around it to turn."),
            _ when _device is { Steered: true, WheelPulls: false } => ("Steer", "Drag the wheel sideways; let go to straighten it."),
            ControlKind.Motion when _device.Steered => ("Steer", "Drag the wheel sideways, as far as you want to turn, and pull it down for a jerk; let go to straighten it. The keys turn it all the way."),
            ControlKind.Motion when _device.Leaned => ("Tilt", "Leans the device that way while held; up lays it on its back."),
            ControlKind.Motion => ("Move", "Moves the device in your hand: go to and fro for a shake, around for a circle, and from corner to corner for a shape."),
            ControlKind.FootMat => ("Feet", "Up runs on the spot and down walks while held; left and right jump to that side."),
            ControlKind.Finger => ("Rub", "Rubs with the finger that is on the touchpad."),
            _ when _device.VerticalOnly || _device.HorizontalOnly => ("Rocker", ""),
            _ => ("Direction pad", "Move and choose."),
        };
        Add("directions", name, usual, keys);
    }

    private void AddAccessories()
    {
        if (_device.TouchScreen is not null)
        {
            Add("touch", "Screen", "Touch it, or drag across it.");
        }
        if (_device.Finger is not null)
        {
            Add("touch", "Touchpad", "Tap to press, drag to rub. The key only rests a finger on it.", "KeyV");
        }
        if (_device.Sword is { } sword)
        {
            Add("depth", "Move sword", "Pushes it in and pulls it out.", "ArrowLeft", "ArrowRight");
            Add("insert", "Thrust", "Hold to push the sword all the way in; release to pull it out.", "KeyV");
            Add("identity", "Sword", string.Join(", ", sword.Identities.Select((identity, index) => $"{index + 1} {identity.Name}")),
                Digits(1, sword.Identities.Length));
        }
        if (_device.Selector is { } selector)
        {
            bool keyed = selector.Encoder is not null;
            string choices = string.Join(", ", selector.Choices.Select((choice, index) => $"{index} {choice.Name}"));
            Add("accessory", selector.Name, keyed ? choices : "Choose it with its own button.",
                keyed ? Digits(0, selector.Choices.Length) : _device.Toggle is not null ? ["KeyF"] : []);
            if (keyed)
            {
                Add("depth", $"Move {selector.Name.ToLowerInvariant()}", "Pushes it in and pulls it out.", "ArrowDown", "ArrowUp");
            }
        }
        if (_device.Microphone is not null)
        {
            Add("microphone", "Microphone", "Tap or hold for a sound.", "KeyB");
        }
        if (_device.MotionContact is not null)
        {
            Add("shake", "Shake", "Hold to keep shaking.", "KeyR");
        }
        if (_device.Swung)
        {
            Add("swing", "Swing", "Swings the sword to that side.", "KeyW", "KeyA", "KeyS", "KeyD");
            Add("shake", "Spin", "Hold to keep spinning the sword.", "KeyR");
        }
        else if (_device.Motion is not null)
        {
            Add("shake", "Shake", _device.HandMoved ? "Shakes the device up and down." : "Shakes the device.",
                "KeyB", _device.Steered ? "ArrowDown" : null);
        }
        if (_device.HandMoved)
        {
            Add("throw", "Throw", "Swings the device as in a throw.", "KeyN");
            Add("jump", "Jump", "Jumps with the device in the hand.", "KeyJ");
        }
        if (_device.FootMat is not null)
        {
            Add("jump", "Jump", "Jumps on the spot.", "KeyJ");
            Add("home", "Home", "Presses the device's home button.", "KeyH");
        }
        if (_device is { Leaned: true, Steered: false })
        {
            Add("flip", "Turn over", "Turns the device upside down and back.", "KeyF");
        }
        if (_device.Flip is not null)
        {
            Add("flip", "Turn over", "Turns the device upside down, where the finger reaches a hard button, and back.", "KeyF");
            Add("press", "Hard button", "Takes the touchpad's place while the device is upside down.", "KeyV");
            Add("tilt", "Tilt", "Drag left or right to lean the device; let go to straighten it.", "KeyQ", "KeyE");
        }
        if (_device.CardSlot is { } slot)
        {
            Add("card", slot.Name, "Insert or eject a card with the card button at the top.");
        }
        if (_device.BarcodeReader is { } reader)
        {
            Add("card", reader.Name, "Choose a card and swipe it.");
        }
        if (_device.NfcReader is { } cards)
        {
            Add("card", cards.Name, "Choose a card and slash it.");
        }
    }

    private void Add(string id, string name, string usual, params string?[] keys)
    {
        string[] codes = [.. keys.OfType<string>()];
        _controls.Add(new HelpControl(id, name, codes, ButtonsFor(id, codes), _texts.Controls.GetValueOrDefault(id, usual)));
    }

    private IReadOnlyList<string> ButtonsFor(string id, string[] codes)
    {
        return id switch
        {
            "accessory" or "identity" => _controller.NamesFor([ControllerMap.NextAccessory]),
            "swing" => ["Right stick"],
            "directions" when _controller.RubsWithStick => ["Right stick"],
            _ => _controller.NamesFor(codes)
        };
    }

    private static string[] Digits(int first, int count)
    {
        return [.. Enumerable.Range(first, Math.Min(count, 10 - first)).Select(digit => $"Digit{digit}")];
    }
}
