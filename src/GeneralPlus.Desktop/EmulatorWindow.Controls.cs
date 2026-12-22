// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using BootMode = GeneralPlus.Core.Chips.Gpl951.BootMode;

namespace GeneralPlus.Desktop;

internal sealed partial class EmulatorWindow
{
    private readonly DeviceProfileCatalog _profiles;
    private readonly KeyboardBindings _bindings;
    private HandheldControls _controls;
    private readonly List<GameButton> _gameButtons = [];
    private readonly Dictionary<string, ToolStripMenuItem> _controlsItems = new();
    private readonly Label? _controlHelp;
    private readonly FingerPad _fingerPad = new();
    private readonly RotaryDial _rotaryDial = new();
    private readonly LeverDial _leverDial = new();
    private readonly Label _fingerHelp = new() { AutoSize = true, Padding = new Padding(12, 12, 0, 0) };
    private readonly int[] _directionSources = new int[4];
    private Panel? _bottomPanel;
    private FlowLayoutPanel? _fingerPanel;
    private bool _fingerVisible;
    private Size _screenSize;

    private void InitializeFingerControls(Panel bottom)
    {
        _bottomPanel = bottom;
        _fingerPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 94,
            Padding = new Padding(12, 3, 0, 0),
            Visible = false
        };
        _fingerPanel.Controls.Add(_fingerPad);
        _fingerPanel.Controls.Add(_rotaryDial);
        _fingerPanel.Controls.Add(_leverDial);
        _fingerPanel.Controls.Add(_fingerHelp);
        InitializeRocker(_fingerPanel);
        _rotaryDial.Turned += TurnRotary;
        _display.TouchRegionChanged += region =>
        {
            lock (_emulation.Gate)
            {
                if (_controls.TouchScreen is not null)
                {
                    _deviceInputs?.SetTouchRegion(region);
                }
            }
        };
        _leverDial.DirectionChanged += direction =>
        {
            SetDirection(0, 2, direction < 0);
            SetDirection(1, 2, direction > 0);
        };
        _fingerPad.FingerHeld += down =>
        {
            if (_controls.Finger is not null)
            {
                SetInput(3, 8, down);
            }
        };
        _fingerPad.DirectionsChanged += mask =>
        {
            for (int direction = 0; direction < 4; direction++)
            {
                SetDirection(direction, 2, (mask & (1 << direction)) != 0);
            }
        };
        bottom.Controls.Add(_fingerPanel);
        _sessionControls.Add(_fingerPad);
        _sessionControls.Add(_rotaryDial);
        _sessionControls.Add(_leverDial);
    }

    private void TurnRotary(int steps, int transitionsPerSecond)
    {
        lock (_emulation.Gate)
        {
            if (_deviceInputs is not null && _controls.Rotary is not null)
            {
                _deviceInputs.SetRotarySpeed(transitionsPerSecond);
                _deviceInputs.TurnRotary(steps);
            }
        }
    }

    private void SetDirection(int direction, int source, bool down)
    {
        lock (_emulation.Gate)
        {
            if (_session is null || !_controls.HasDirections)
            {
                return;
            }
            if (down)
            {
                _directionSources[direction] |= source;
            }
            else
            {
                _directionSources[direction] &= ~source;
            }
            _deviceInputs?.SetDirection(direction, _directionSources[direction] != 0);
            if (_controls.Lever is not null)
            {
                _leverDial.ShowDirection((_directionSources[1] != 0 ? 1 : 0) - (_directionSources[0] != 0 ? 1 : 0));
            }
        }
    }

    private void InitializeControlsMenu(MenuStrip menu)
    {
        var controls = new ToolStripMenuItem("Controls");
        var choices = new[] { ("auto", "Automatic") }
            .Concat(_profiles.Profiles.Select(profile => (profile.Id, profile.Name)));
        foreach ((string key, string name) in choices)
        {
            var item = new ToolStripMenuItem(name);
            item.Click += (_, _) => SelectControls(key);
            controls.DropDownItems.Add(item);
            _controlsItems.Add(key, item);
        }
        menu.Items.Add(controls);
        ConfigureControls(_profiles.Resolve([], _options.Controls));
    }

    private void SelectControls(string selection)
    {
        WithPausedSelection(() =>
        {
            byte[] game = _session is not null ? File.ReadAllBytes(_options.GamePath) : [];
            bool hasBootRom = _session is not null
                && LoaderFor(_options.GamePath, selection, _options.BootMode) == BootMode.ReferenceRom;
            HandheldControls next = _profiles.Resolve(game, selection, hasBootRom);
            _session?.ValidateProfile(next);
            bool restart = _session is not null && !_controls.Definition.HasSameHardware(next.Definition);
            if (restart)
            {
                lock (_emulation.Gate)
                {
                    _cards.SaveAsync(Machine).GetAwaiter().GetResult();
                }
            }
            ReleaseInputs();
            _options = _options.WithControls(selection);
            if (restart)
            {
                Machine.Reset();
                ScheduleAutosave(0);
                _initialFrame = 0;
                _statusFrame = 0;
            }
            ConfigureControls(next);
            if (_session is not null)
            {
                _presentedFrame = -1;
                _display.Present(Machine.Pixels, Machine.PixelWidth, Machine.PixelHeight);
                UpdateStatus();
            }
        });
    }

    private void ConfigureControls(HandheldControls? selection = null)
    {
        lock (_emulation.Gate)
        {
            if (selection is not null)
            {
                _controls = selection;
                if (_session is not null)
                {
                    _controls.ConfigureHardware(Machine);
                }
            }
            UpdateCardMenuAvailability();
            _display.TouchEnabled = _controls.TouchScreen is not null;
            if (_session is not null)
            {
                _deviceInputs = new DeviceInputs(Machine, _controls);
            }
            ConfigureSwordControls();
            ConfigureMotionControls();
            ConfigureSelectorControls();
            ConfigureBarcodeControls();
            _fingerPad.Visible = !_controls.HorizontalOnly;
            _rotaryDial.Visible = _controls.Kind == ControlKind.Rotary;
            _leverDial.Visible = _controls.Kind == ControlKind.Lever;
            _leverDial.TravelDegrees = _controls.Lever?.TravelDegrees ?? 35;
            _rotaryDial.TransitionsPerRevolution = _controls.Rotary?.TransitionsPerRevolution ?? 48;
            _controlsItems["auto"].Checked = _options.Controls.Equals("auto", StringComparison.OrdinalIgnoreCase);
            foreach (HandheldControls profile in _profiles.Profiles)
            {
                ToolStripMenuItem item = _controlsItems[profile.Id];
                item.Available = _session is null || _controls.CanSwitchTo(profile);
                item.Checked = profile.Id.Equals(_options.Controls, StringComparison.OrdinalIgnoreCase);
            }
            for (int index = 0; index < _gameButtons.Count; index++)
            {
                GameButton button = _gameButtons[index];
                button.Visible = index < _controls.ButtonCount;
                if (button.Visible)
                {
                    string label = _controls.ButtonLabel(index);
                    string symbol = _controls.ButtonSymbol(index);
                    if (symbol != _controls.ButtonId(index))
                    {
                        label = $"{symbol} {label}";
                    }
                    button.Text = $"{label} · {_bindings.Describe("button." + _controls.ButtonId(index))}";
                    button.Width = Math.Max(_controls.Microphone is not null ? 80 : 104,
                        TextRenderer.MeasureText(button.Text, button.Font).Width + 24);
                }
            }
            if (_controls.Finger is not null)
            {
                _gameButtons[3].Visible = true;
                _gameButtons[3].Text = $"Finger · {_bindings.Describe("finger.contact")}";
            }
            UniformButtonWidths();
            _microphoneButton.Visible = _controls.Microphone is not null;
            _microphoneButton.Text = $"Tap · {_bindings.Describe("microphone")}";
            _microphoneButton.Width = 80;
            _fingerHelp.Text = $"Drag here, or hold {_bindings.Describe("finger.contact")} and use direction keys.\n"
                + $"Hold contact + {_bindings.Describe("direction.up")} at a doorway to enter.\n"
                + "Release your finger to use the primary buttons.";
            _fingerPad.AccessibleName = _controls.Finger is not null ? "Finger joystick" : "Joystick";
            if (_controls.Finger is null && _controls.HasDirections)
            {
                _fingerHelp.Text = "Drag here, or use the direction keys.\n"
                    + $"Left: {_bindings.Describe("direction.left")} · Right: {_bindings.Describe("direction.right")}\n"
                    + $"Up: {_bindings.Describe("direction.up")} · Down: {_bindings.Describe("direction.down")}";
            }
            if (_controls.Lever is { } lever)
            {
                _fingerHelp.Text = "Drag the lever left or right and hold.\nRelease to return to neutral.\n"
                    + $"← {lever.LeftLabel} · → {lever.RightLabel}";
            }
            else if (_controls.Motion is not null)
            {
                _fingerPad.AccessibleName = "Tilt controller";
                _fingerHelp.Text = "Drag here or use arrow keys to tilt.\n"
                    + "Release directions to hold the device still.\n"
                    + "Use Shake and Throw for motion gestures.";
            }
            else if (_controls.Rotary is not null)
            {
                _fingerPad.AccessibleName = "Crank controller";
                _fingerHelp.Text = "Drag around the handle to turn it.\n"
                    + "Your movement sets the speed.\n"
                    + "Left / Right keys turn slowly.";
            }
            ConfigureRocker();
            if (_fingerPanel is not null && _bottomPanel is not null)
            {
                bool show = _controls.HasDirections || _controls.Kind is ControlKind.Sword or ControlKind.Selector;
                _fingerPanel.Visible = _controls.HasDirections && _controls.Selector?.Encoder is null;
                _bottomPanel.Height = (show ? 206 : 112) + (_controls.BarcodeReader is null ? 0 : BarcodePanelHeight);
                if (_controls.Motion is not null)
                {
                    MinimumSize = new Size(Math.Max(MinimumSize.Width, 600), MinimumSize.Height);
                    ClientSize = new Size(Math.Max(ClientSize.Width, 600), ClientSize.Height);
                }
                if (_fingerVisible != show)
                {
                    int delta = show ? 94 : -94;
                    MinimumSize = new Size(MinimumSize.Width, MinimumSize.Height + delta);
                    ClientSize = new Size(ClientSize.Width, ClientSize.Height + delta);
                    _fingerVisible = show;
                }
            }
            FitScreen();
            _controlHelp?.Text = $"{_controls.Name} · {_controls.Definition.Help}";
        }
    }

    // Grow the window to show a display larger than 128 by 128 at twice its size; the
    // game sets the size when it programs the display, so this runs again on a change.
    private void FitScreen()
    {
        if (_session is null)
        {
            return;
        }
        _screenSize = new Size(Machine.PixelWidth, Machine.PixelHeight);
        if (_bottomPanel is not null && (_screenSize.Width > 128 || _screenSize.Height > 128))
        {
            ClientSize = new Size(
                Math.Max(ClientSize.Width, _screenSize.Width * 2 + 24),
                Math.Max(ClientSize.Height, _screenSize.Height * 2 + _bottomPanel.Height + 80));
        }
    }
}
