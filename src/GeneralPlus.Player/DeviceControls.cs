// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using GeneralPlus.Devices;
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

/// <summary>
/// The open device's buttons, for the mouse and touch: directions on the left and buttons on
/// the right, arranged and labelled as in the web interface (TouchControls.razor).
/// </summary>
internal sealed class DeviceControls : Panel
{
    private readonly Dictionary<string, GameButton> _keys = [];
    private EmulatorClient? _client;
    private HandheldControls? _shown;
    private GameButton? _toggle;

    /// <summary>Show the controls of the device <paramref name="client"/> has open.</summary>
    public void Update(EmulatorClient client)
    {
        _client = client;
        if (!ReferenceEquals(_shown, client.Controls))
        {
            _shown = client.Controls;
            Build();
        }
        _toggle?.Classes.Set("on", client.SelectedAccessory == 1);
    }

    /// <summary>Show a key's button up or down.</summary>
    public void ShowKey(string code, bool down)
    {
        if (_keys.TryGetValue(code, out GameButton? button))
        {
            button.ShowKey(down);
        }
    }

    private void Build()
    {
        Children.Clear();
        _keys.Clear();
        _toggle = null;
        if (_shown is not { } controls)
        {
            return;
        }
        Control actions = ActionButtons(controls);
        Classes.Set("buttons-only", !controls.HasDirections);
        if (controls.HasDirections)
        {
            Control directions = controls.HorizontalOnly || controls.VerticalOnly ? Rocker(controls) : DirectionPad(controls);
            directions.HorizontalAlignment = HorizontalAlignment.Left;
            directions.VerticalAlignment = VerticalAlignment.Center;
            Children.Add(directions);
        }
        Children.Add(actions);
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
            string icon = controls.Kind == ControlKind.Rotary
                ? end == 0 ? "IconRotateLeft" : "IconRotateRight"
                : ArrowIcon(first + end);
            button.Child = Face(Icon(icon, 18), controls.DirectionLabel(first + end));
            rocker.Children.Add(button);
        }
        return rocker;
    }

    private GameButton Direction(HandheldControls controls, int direction, string style)
    {
        (string code, string arrow) = direction switch
        {
            0 => ("ArrowLeft", "←"),
            1 => ("ArrowRight", "→"),
            2 => ("ArrowUp", "↑"),
            _ => ("ArrowDown", "↓")
        };
        return Button(KeyboardMap.FirstDirection + direction, code, controls.DirectionLabel(direction), arrow, style);
    }

    private StackPanel ActionButtons(HandheldControls controls)
    {
        var buttons = new List<Control>();
        for (int input = 0; input < Math.Min(controls.ButtonCount, KeyboardMap.FirstDirection); input++)
        {
            string id = controls.ButtonId(input);
            string label = controls.ButtonLabel(input);
            string? key = KeyboardMap.KeyFor(id);
            buttons.Add(Action(input, key, label, Symbol(controls.ButtonSymbol(input)), label == id ? null : label));
        }
        if (controls.MotionContact is not null)
        {
            buttons.Add(Action(KeyboardMap.MotionHold, "R", "Hold to shake", Symbol("↔"), "Shake"));
        }
        if (controls.Microphone is not null)
        {
            // An icon, not a letter: the device's own buttons already use letters such as B.
            buttons.Add(Action(KeyboardMap.Microphone, "B", "Microphone: hold to make a sound",
                Icon("IconMicrophone", 18), "Mic"));
        }
        if (controls.Finger is not null)
        {
            buttons.Add(Action(KeyboardMap.FingerContact, "V", "Touch sensor", Symbol("V"), "Touch"));
        }
        if (controls.Selector is { Encoder: null, Choices.Length: 2 } selector)
        {
            _toggle = new GameButton(ToggleAccessory) { Child = Face(Icon("IconHandheld", 18), selector.Name) };
            Describe(_toggle, $"{selector.Name}: {selector.Choices[0].Name} / {selector.Choices[1].Name}", null);
            _toggle.Classes.Add("action");
            buttons.Add(WithKey(_toggle, null));
        }
        return Rows(buttons, controls.HasDirections ? Math.Max(2, (buttons.Count + 1) / 2) : buttons.Count);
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

    private StackPanel Action(int input, string? key, string name, Control symbol, string? caption)
    {
        GameButton button = Button(input, key is null ? null : $"Key{key}", name, key, "action");
        button.Child = Face(symbol, caption);
        return WithKey(button, key);
    }

    private GameButton Button(int input, string? code, string name, string? key, string style)
    {
        var button = new GameButton(down => _client?.SetInput(input, down)) { KeyCode = code };
        button.Classes.Add(style);
        Describe(button, name, key);
        if (code is not null)
        {
            _keys[code] = button;
        }
        return button;
    }

    private static void Describe(GameButton button, string name, string? key)
    {
        AutomationProperties.SetName(button, name);
        ToolTip.SetTip(button, key is null ? name : $"{name} ({key})");
    }

    private static StackPanel WithKey(GameButton button, string? key)
    {
        return new StackPanel
        {
            Spacing = 4,
            Children = { button, new TextBlock { Classes = { "key" }, Text = key ?? string.Empty } }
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
