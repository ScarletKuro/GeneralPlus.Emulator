// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

/// <summary>
/// The open device's buttons, for the mouse and touch: directions on the left and buttons on
/// the right, arranged and labelled as in the web interface (TouchControls.razor).
/// </summary>
internal sealed class DeviceControls : Panel
{
    private static readonly Color BrakeGrip = Color.Parse("#FF977F");
    private static readonly Color LeverGrip = Color.Parse("#83CAFF");
    private readonly Dictionary<string, Action<bool>> _keys = [];
    private EmulatorClient? _client;

    /// <summary>Raised to choose a card for the device's barcode reader.</summary>
    public event Action<BarcodeReaderProfile>? CardsRequested;

    private HandheldControls? _shown;
    private KeyLayout _layout = KeyLayout.Default;
    private GameButton? _toggle;
    private GameButton? _turnOver;
    private FingerPad? _pad;
    private GameButton? _hardButton;
    private bool _flipped;
    private Decorator? _finger;
    private AccessorySlot? _slot;
    private StickControl? _sticks;
    private SwordControl? _sword;
    private NotchLever? _brake;
    private NotchLever? _power;
    private NotchLever? _gear;

    /// <summary>Show the controls of the device <paramref name="client"/> has open.</summary>
    public void Update(EmulatorClient client, KeyLayout keys)
    {
        _client = client;
        if (!ReferenceEquals(_shown, client.Controls) || !ReferenceEquals(_layout, keys))
        {
            _layout = keys;
            _shown = client.Controls;
            Build();
        }
        _toggle?.Classes.Set("on", client.SelectedAccessory == 1);
        ShowWayUp(client.Flipped);
        _slot?.Show(client.SelectedAccessory);
        _sticks?.Show(client);
        _sword?.Show(client);
        _brake?.Show(client.Brake);
        _power?.Show(client.Power);
        _gear?.Show(client.Gear);
    }

    /// <summary>Show a key's button up or down.</summary>
    public void ShowKey(string code, bool down)
    {
        if (_keys.TryGetValue(code, out Action<bool>? show))
        {
            show(down);
        }
    }

    private void Build()
    {
        Children.Clear();
        _keys.Clear();
        _toggle = null;
        _turnOver = null;
        _pad = null;
        _hardButton = null;
        _finger = null;
        _slot = null;
        _sticks = null;
        _sword = null;
        _brake = null;
        _power = null;
        _gear = null;
        if (_shown is not { } controls)
        {
            return;
        }
        if (controls.Kind == ControlKind.TrainLevers)
        {
            Classes.Set("buttons-only", false);
            _brake = Lever("Brake", _layout.NamesFor("KeyW", "KeyS"), ["Off", "Light", "Full"], BrakeGrip, InputActions.Brake);
            _power = Lever("Power", _layout.NamesFor("ArrowUp", "ArrowDown"), ["Off", "Slow", "Fast"], LeverGrip, InputActions.Power);
            Children.Add(ControlSide(HorizontalAlignment.Left, [ActionButton(controls, 2), ActionButton(controls, 0)], _brake));
            Children.Add(ControlSide(HorizontalAlignment.Right, [ActionButton(controls, 1), ActionButton(controls, 3)], _power));
            return;
        }
        if (controls.GearLever is { } gears)
        {
            Classes.Set("buttons-only", false);
            _gear = Lever("Gear", _layout.NamesFor("ArrowUp", "ArrowDown"), [.. gears.Notches.Select(notch => notch.Name)], LeverGrip, InputActions.Gear);
            StackPanel steering = SteeringWheel(pulls: false);
            steering.HorizontalAlignment = HorizontalAlignment.Left;
            steering.VerticalAlignment = VerticalAlignment.Center;
            Children.Add(steering);
            List<Control> buttons = [.. Enumerable.Range(0, controls.ButtonCount).Select(input => ActionButton(controls, input))];
            Children.Add(ControlSide(HorizontalAlignment.Right, buttons, _gear));
            return;
        }
        if (controls.Swung)
        {
            Classes.Set("buttons-only", false);
            BuildSword(controls);
            return;
        }
        Control actions = ActionButtons(controls);
        var beside = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 16,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (HasSlot(controls) && controls.Selector is { } selector)
        {
            _slot = new AccessorySlot(selector, index => _client?.SelectAccessory(index));
            beside.Children.Add(_slot);
        }
        if (controls.Selector is { Encoder: not null } sticks)
        {
            _sticks = new StickControl(sticks);
            beside.Children.Add(_sticks);
        }
        if (controls.Sword is { } sword)
        {
            _sword = new SwordControl(sword);
            beside.Children.Add(_sword);
        }
        if (controls.HasDirections)
        {
            beside.Children.Add(Directions(controls));
        }
        Classes.Set("buttons-only", beside.Children.Count == 0);
        Children.Add(beside);
        Children.Add(actions);
    }

    private NotchLever Lever(string name, string keys, string[] notches, Color grip, string action)
    {
        return new NotchLever(name, keys, notches, grip, notch => _client?.Send(new InputCommand(action, notch)));
    }

    // One hand holds the special move, or steps aside while the sword aims, as the other swings:
    // each has its buttons above its own pad.
    private void BuildSword(HandheldControls controls)
    {
        int aim = controls.Definition.Lean?.AimButton is { } id ? controls.ButtonIndex(id) : -1;
        List<Control> others = [.. Enumerable.Range(0, controls.ButtonCount).Where(input => input != aim).Select(input => ActionButton(controls, input))];
        Control spin = Action(KeyboardMap.MotionHold, "KeyR", "Hold to spin the sword", Icon("IconRotateRight", 18), "Spin");
        Children.Add(ControlSide(HorizontalAlignment.Left, others, DirectionPad(controls)));
        Children.Add(ControlSide(HorizontalAlignment.Right, [ActionButton(controls, aim), spin], Sword()));
    }

    private static StackPanel ControlSide(HorizontalAlignment side, List<Control> buttons, Control pad)
    {
        pad.HorizontalAlignment = HorizontalAlignment.Center;
        StackPanel rows = Rows(buttons, 2);
        rows.Classes.Clear();
        return new StackPanel
        {
            Spacing = 8,
            HorizontalAlignment = side,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { rows, pad }
        };
    }

    private StackPanel Sword()
    {
        var pad = new SwingPad(move => _client?.Send(move == SwordMove.Spin
            ? new InputCommand(InputActions.MotionShake) : new InputCommand(InputActions.MotionSwing, (int)move)));
        AutomationProperties.SetName(pad, "Sword");
        string keys = _layout.NamesFor("KeyW", "KeyA", "KeyS", "KeyD");
        ToolTip.SetTip(pad, $"Flick to swing ({keys}), circle to spin (hold {_layout.NameFor("KeyR")})");
        _keys["KeyA"] = down => pad.ShowKey(SwordMove.Left, down);
        _keys["KeyD"] = down => pad.ShowKey(SwordMove.Right, down);
        _keys["KeyW"] = down => pad.ShowKey(SwordMove.Up, down);
        _keys["KeyS"] = down => pad.ShowKey(SwordMove.Down, down);
        Action<bool> showButton = _keys["KeyR"];
        _keys["KeyR"] = down =>
        {
            showButton(down);
            pad.ShowKey(SwordMove.Spin, down);
        };
        return new StackPanel { Spacing = 2, Children = { pad, new TextBlock { Classes = { "key" }, Text = $"Swing  {keys}" } } };
    }

    // An accessory with two positions is a button among the others instead.
    private static bool HasSlot(HandheldControls controls)
    {
        return controls.Selector is { Encoder: null } selector && selector.Choices.Length != 2;
    }

    private Control Directions(HandheldControls controls)
    {
        if (controls.Lever is { } lever)
        {
            return Lever(lever);
        }
        if (controls.Straw is not null)
        {
            return StrawCup();
        }
        if (controls.Rotary is { } rotary)
        {
            return Wheel(controls, rotary);
        }
        if (controls.Finger is not null)
        {
            return Finger(controls);
        }
        if (controls.Steered)
        {
            return SteeringWheel(controls.WheelPulls);
        }
        if (controls.VerticalOnly || controls.HorizontalOnly)
        {
            return Rocker(controls);
        }
        return controls.Leaned ? TiltPad(controls) : DirectionPad(controls);
    }

    // The touchpad and, for a device played both ways up, the hard button that takes its place and the lean.
    private StackPanel Finger(HandheldControls controls)
    {
        _pad = Touchpad();
        _finger = new Decorator { Child = _pad };
        var column = new StackPanel { Spacing = 4, Children = { _finger, new TextBlock { Classes = { "key" }, Text = _layout.NameFor("KeyV") } } };
        if (controls.Flip is not null)
        {
            _hardButton = Button(KeyboardMap.FingerContact, null, "Hard button", "hard");
            _hardButton.Child = new Border { Classes = { "hard-cap" } };
            Describe(_hardButton, "Hold and let go", "KeyV");
            Action<bool> showPad = _keys["KeyV"];
            _keys["KeyV"] = down =>
            {
                showPad(down);
                _hardButton.ShowKey(down);
            };
            column.Children.Add(Tilt());
        }
        return column;
    }

    private StackPanel Tilt()
    {
        var bar = new TiltBar(percent => _client?.SetTilt(percent));
        AutomationProperties.SetName(bar, "Tilt");
        ToolTip.SetTip(bar, $"Drag left or right to tilt the device ({_layout.NamesFor("KeyQ", "KeyE")})");
        _keys["KeyQ"] = down => bar.ShowKey(-1, down);
        _keys["KeyE"] = down => bar.ShowKey(1, down);
        return new StackPanel
        {
            Spacing = 2,
            Children = { bar, new TextBlock { Classes = { "key" }, Text = $"Tilt  {_layout.NamesFor("KeyQ", "KeyE")}" } }
        };
    }

    private StackPanel SteeringWheel(bool pulls)
    {
        Action? pull = pulls ? () => _client?.Send(new InputCommand(InputActions.MotionShake)) : null;
        var wheel = new TiltBar(percent => _client?.SetTilt(percent), wheel: true, pull);
        AutomationProperties.SetName(wheel, "Steering wheel");
        string steer = $"Drag left or right to steer ({_layout.NamesFor("ArrowLeft", "ArrowRight")})";
        ToolTip.SetTip(wheel, pulls ? $"{steer}, down to pull ({_layout.NameFor("ArrowDown")} or {_layout.NameFor("KeyB")})" : steer);
        _keys["ArrowLeft"] = down => wheel.ShowKey(-1, down);
        _keys["ArrowRight"] = down => wheel.ShowKey(1, down);
        if (pulls)
        {
            _keys["ArrowDown"] = wheel.ShowPullKey;
        }
        return new StackPanel { Spacing = 2, Children = { wheel, new TextBlock { Classes = { "key" }, Text = pulls ? "Steer · Pull ↓" : "Steer" } } };
    }

    // The game lets go of everything held when the device is turned over, so the drawings do too.
    private void ShowWayUp(bool flipped)
    {
        if (flipped != _flipped)
        {
            _flipped = flipped;
            foreach (Visual control in this.GetVisualDescendants().ToArray())
            {
                if (control is GameButton button && button != _turnOver)
                {
                    button.LetGo();
                }
                else if (control is TiltBar bar)
                {
                    bar.LetGo();
                }
            }
            _hardButton?.LetGo();
        }
        _turnOver?.Classes.Set("on", flipped);
        if (_finger is not null)
        {
            _finger.Child = flipped && _hardButton is not null ? _hardButton : _pad;
        }
    }

    private FingerPad Touchpad()
    {
        var pad = new FingerPad((input, down) => _client?.SetInput(input, down));
        AutomationProperties.SetName(pad, "Touchpad");
        ToolTip.SetTip(pad, $"Tap to press, drag to rub ({_layout.NameFor("KeyV")} with {_layout.NamesFor("ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight")})");
        foreach (string code in (string[])["KeyV", "ArrowLeft", "ArrowRight", "ArrowUp", "ArrowDown"])
        {
            _keys[code] = down => pad.ShowKey(code, down);
        }
        return pad;
    }

    private StackPanel Lever(LeverProfile profile)
    {
        var lever = new SpringLever(profile.TravelDegrees, (side, down) => _client?.SetInput(KeyboardMap.FirstDirection + side, down))
        {
            HorizontalAlignment = HorizontalAlignment.Center
        };
        AutomationProperties.SetName(lever, "Lever");
        ToolTip.SetTip(lever, $"Drag left or right and hold ({_layout.NamesFor("ArrowLeft", "ArrowRight")})");
        _keys["ArrowLeft"] = down => lever.ShowKey(0, down);
        _keys["ArrowRight"] = down => lever.ShowKey(1, down);
        TextBlock[] names = [SideLabel(profile.LeftLabel, 0), SideLabel(profile.RightLabel, 1)];
        lever.SideShown += held =>
        {
            for (int side = 0; side < names.Length; side++)
            {
                names[side].Classes.Set("held", side == held);
            }
        };
        var labels = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 4 };
        labels.Children.AddRange(names);
        return new StackPanel { Width = 140, Spacing = 2, Children = { lever, labels } };
    }

    private StackPanel StrawCup()
    {
        var straw = new Straw((direction, down) => _client?.SetInput(KeyboardMap.FirstDirection + direction, down))
        {
            HorizontalAlignment = HorizontalAlignment.Center
        };
        AutomationProperties.SetName(straw, "Straw");
        ToolTip.SetTip(straw, $"Drag from side to side to stir ({_layout.NamesFor("ArrowLeft", "ArrowRight")}), down to push ({_layout.NameFor("ArrowDown")})");
        _keys["ArrowLeft"] = down => straw.ShowKey(0, down);
        _keys["ArrowRight"] = down => straw.ShowKey(1, down);
        _keys["ArrowDown"] = down => straw.ShowKey(Straw.Push, down);
        TextBlock[] names = [SideLabel("Stir", 0), SideLabel("Push ↓", 1)];
        straw.HeldShown += (stirring, pushed) =>
        {
            names[0].Classes.Set("held", stirring);
            names[1].Classes.Set("held", pushed);
        };
        var labels = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 4 };
        labels.Children.AddRange(names);
        return new StackPanel { Width = 140, Spacing = 2, Children = { straw, labels } };
    }

    private static TextBlock SideLabel(string text, int column)
    {
        var label = new TextBlock { Classes = { "slot-detail" }, Text = text, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
        Grid.SetColumn(label, column);
        return label;
    }

    // A wheel to drag, and buttons that click it round at the device's own pace.
    private StackPanel Wheel(HandheldControls controls, RotaryProfile rotary)
    {
        var wheel = new RotaryWheel(rotary.DetentsPerRevolution, rotary.DetentsPerSecond, detents => _client?.TurnHandle(detents));
        AutomationProperties.SetName(wheel, "Rotating handle");
        ToolTip.SetTip(wheel, "Drag in a circle to turn the handle");
        var buttons = new StackPanel { Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
        for (int direction = 0; direction < 2; direction++)
        {
            int side = direction;
            GameButton button = Direction(controls, direction, "turn");
            button.PressedChanged = down => wheel.ShowKey(side, down);
            button.Child = Icon(direction == 0 ? "IconRotateLeft" : "IconRotateRight", 20);
            buttons.Children.Add(button);
        }
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { wheel, buttons } };
    }

    // Its arrows lean the device, which a plain direction pad would not tell.
    private StackPanel TiltPad(HandheldControls controls)
    {
        return new StackPanel
        {
            Spacing = 2,
            Children = { DirectionPad(controls), new TextBlock { Classes = { "key" }, Text = "Tilt" } }
        };
    }

    private Grid DirectionPad(HandheldControls controls)
    {
        var pad = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("50,50,50"),
            RowDefinitions = new RowDefinitions("50,50,50")
        };
        var center = new Border { Classes = { "pad-center" } };
        Grid.SetColumn(center, 1);
        Grid.SetRow(center, 1);
        pad.Children.Add(center);
        // Numbered left, right, up, down.
        ReadOnlySpan<(int Column, int Row)> places = [(0, 1), (2, 1), (1, 0), (1, 2)];
        for (int direction = 0; direction < places.Length; direction++)
        {
            GameButton button = Direction(controls, direction, "direction");
            button.Child = Icon(ArrowIcon(direction), 24);
            Grid.SetColumn(button, places[direction].Column);
            Grid.SetRow(button, places[direction].Row);
            pad.Children.Add(button);
        }
        return pad;
    }

    // Two directions on one axis: the two ends, labelled with what they do.
    private StackPanel Rocker(HandheldControls controls)
    {
        bool vertical = controls.VerticalOnly;
        var rocker = new StackPanel
        {
            Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal,
            Spacing = 3
        };
        int first = vertical ? 2 : 0;
        for (int end = 0; end < 2; end++)
        {
            GameButton button = Direction(controls, first + end, "rocker");
            button.CornerRadius = (vertical, end) switch
            {
                (true, 0) => new CornerRadius(32, 32, 8, 8),
                (true, _) => new CornerRadius(8, 8, 32, 32),
                (false, 0) => new CornerRadius(32, 8, 8, 32),
                _ => new CornerRadius(8, 32, 32, 8)
            };
            button.Child = Face(Icon(ArrowIcon(first + end), 18), controls.DirectionLabel(first + end));
            rocker.Children.Add(button);
        }
        return rocker;
    }

    private GameButton Direction(HandheldControls controls, int direction, string style)
    {
        string code = direction switch
        {
            0 => "ArrowLeft",
            1 => "ArrowRight",
            2 => "ArrowUp",
            _ => "ArrowDown"
        };
        return Button(KeyboardMap.FirstDirection + direction, code, controls.DirectionLabel(direction), style);
    }

    private StackPanel ActionButtons(HandheldControls controls)
    {
        var buttons = new List<Control>();
        for (int input = 0; input < Math.Min(controls.ButtonCount, KeyboardMap.FirstDirection); input++)
        {
            buttons.Add(ActionButton(controls, input));
        }
        if (controls.MotionContact is not null)
        {
            buttons.Add(Action(KeyboardMap.MotionHold, "KeyR", "Hold to shake", Icon("IconShake", 18), "Shake"));
        }
        if (controls.Microphone is not null)
        {
            // An icon, not a letter: the device's own buttons already use letters such as B.
            buttons.Add(Action(KeyboardMap.Microphone, "KeyB", "Microphone: hold to make a sound",
                Icon("IconMicrophone", 18), "Mic"));
        }
        if (controls.Sword is not null)
        {
            buttons.Add(Action(KeyboardMap.SwordHold, "KeyV", "Hold to push the sword all the way in", Icon("IconLeft", 18), "Thrust"));
        }
        if (controls.Motion is not null)
        {
            buttons.Add(Gesture(InputActions.MotionShake, "KeyB", Icon("IconShake", 18), "Shake"));
        }
        if (controls.HandMoved)
        {
            buttons.Add(Gesture(InputActions.MotionThrow, "KeyN", Icon("IconThrow", 18), "Throw"));
            buttons.Add(Gesture(InputActions.MotionJump, "KeyJ", Icon("IconJump", 18), "Jump"));
        }
        if (controls.FootMat is not null)
        {
            buttons.Add(Gesture(InputActions.MatJump, "KeyJ", Icon("IconJump", 18), "Jump"));
            buttons.Add(Gesture(InputActions.MatHome, "KeyH", Icon("IconHome", 18), "Home"));
        }
        if (controls.TurnsOver)
        {
            _turnOver = new GameButton(TurnOver) { KeyCode = "KeyF", Child = Face(Icon("IconTurnOver", 18), "Turn over") };
            Describe(_turnOver, "Turn the device upside down or back", "KeyF");
            _turnOver.Classes.Add("action");
            _keys["KeyF"] = _turnOver.ShowKey;
            buttons.Add(WithKey(_turnOver, "KeyF"));
        }
        if (controls.Toggle is { } selector)
        {
            _toggle = new GameButton(ToggleAccessory) { KeyCode = "KeyF", Child = Face(Icon("IconHandheld", 18), selector.Name) };
            Describe(_toggle, $"{selector.Name}: {selector.Choices[0].Name} / {selector.Choices[1].Name}", "KeyF");
            _toggle.Classes.Add("action");
            _keys["KeyF"] = _toggle.ShowKey;
            buttons.Add(WithKey(_toggle, "KeyF"));
        }
        if (controls.BarcodeReader is { } reader)
        {
            buttons.Add(BarcodeButton(reader));
        }
        if (controls.NfcReader is { } nfc)
        {
            buttons.Add(NfcButton(nfc));
        }
        return Rows(buttons, controls.HasDirections || HasSlot(controls) || controls is { Sword: not null } or { Selector.Encoder: not null } ? Math.Max(2, (buttons.Count + 1) / 2) : buttons.Count);
    }

    private StackPanel BarcodeButton(BarcodeReaderProfile reader)
    {
        return PanelButton(_ => CardsRequested?.Invoke(reader), "IconCard", reader.Name, $"Choose and swipe a {reader.Name.ToLowerInvariant()}");
    }

    private StackPanel NfcButton(NfcReaderProfile reader)
    {
        var cards = new NfcCards(reader, number => _client?.Send(new InputCommand(InputActions.NfcSlash, number)));
        return PanelButton(cards.Open, "IconNfcCard", reader.Name, $"Choose and slash a {reader.Name.ToLowerInvariant()}");
    }

    private StackPanel PanelButton(Action<Control> open, string icon, string name, string description)
    {
        GameButton? button = null;
        // Opens on release, and only when let go on the button itself.
        button = new GameButton(down =>
        {
            if (!down && button is { IsPointerOver: true } anchor)
            {
                open(anchor);
            }
        })
        {
            Child = Face(Icon(icon, 18), name)
        };
        button.Classes.Add("action");
        Describe(button, description, null);
        return WithKey(button, null);
    }

    // Rows of equal length, with a shorter last one centred under them.
    private static StackPanel Rows(List<Control> buttons, int perRow)
    {
        var rows = new StackPanel { Classes = { "action-buttons" }, Spacing = 6 };
        foreach (Control[] row in buttons.Chunk(Math.Max(1, perRow)))
        {
            var line = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 12,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            line.Children.AddRange(row);
            rows.Children.Add(line);
        }
        return rows;
    }

    private void ToggleAccessory(bool down)
    {
        if (down && _client is { } client)
        {
            client.SelectAccessory(1 - client.SelectedAccessory);
        }
    }

    private void TurnOver(bool down)
    {
        if (down && _client is { } client)
        {
            client.Flip(!client.Flipped);
        }
    }

    // A gesture runs its course once started, so only the press counts.
    private StackPanel Gesture(string action, string code, Control symbol, string caption)
    {
        var button = new GameButton(down =>
        {
            if (down)
            {
                _client?.Send(new InputCommand(action));
            }
        })
        {
            KeyCode = code,
            Child = Face(symbol, caption)
        };
        button.Classes.Add("action");
        Describe(button, caption, code);
        _keys[code] = button.ShowKey;
        return WithKey(button, code);
    }

    private StackPanel ActionButton(HandheldControls controls, int input)
    {
        string id = controls.ButtonId(input);
        string label = controls.ButtonLabel(input);
        return Action(input, KeyboardMap.CodeFor(id), label, Symbol(controls.ButtonSymbol(input)), label == id ? null : label);
    }

    private StackPanel Action(int input, string? code, string name, Control symbol, string? caption)
    {
        GameButton button = Button(input, code, name, "action");
        button.Child = Face(symbol, caption);
        return WithKey(button, code);
    }

    private GameButton Button(int input, string? code, string name, string style)
    {
        var button = new GameButton(down => _client?.SetInput(input, down)) { KeyCode = code };
        button.Classes.Add(style);
        Describe(button, name, code);
        if (code is not null)
        {
            _keys[code] = button.ShowKey;
        }
        return button;
    }

    private void Describe(GameButton button, string name, string? code)
    {
        AutomationProperties.SetName(button, name);
        ToolTip.SetTip(button, code is null ? name : $"{name} ({_layout.NameFor(code)})");
    }

    private StackPanel WithKey(GameButton button, string? code)
    {
        return new StackPanel
        {
            Spacing = 4,
            Children = { button, new TextBlock { Classes = { "key" }, Text = code is null ? string.Empty : _layout.NameFor(code) } }
        };
    }

    private static StackPanel Face(Control symbol, string? caption)
    {
        var face = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2, Children = { symbol } };
        if (caption is not null)
        {
            face.Children.Add(new TextBlock { Classes = { "caption" }, Text = caption });
        }
        return face;
    }

    private static TextBlock Symbol(string text) => new() { Classes = { "symbol" }, Text = text };

    private static AppIcon Icon(string name, double size)
    {
        return new AppIcon
        {
            Width = size,
            Height = size,
            Lines = Application.Current?.FindResource(name) as Geometry
        };
    }

    private static string ArrowIcon(int direction) => direction switch
    {
        0 => "IconLeft",
        1 => "IconRight",
        2 => "IconUp",
        _ => "IconDown"
    };
}
