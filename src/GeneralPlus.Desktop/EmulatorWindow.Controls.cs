// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Desktop;

internal sealed partial class EmulatorWindow
{
    private readonly DeviceProfileCatalog _profiles;
    private readonly KeyboardBindings _bindings;
    private HandheldControls _controls = null!;
    private readonly List<GameButton> _gameButtons = new();
    private readonly Dictionary<string, ToolStripMenuItem> _controlsItems = new();
    private Label? _controlHelp;
    private readonly FingerPad _fingerPad = new();
    private readonly Label _fingerHelp = new() { AutoSize = true, Padding = new Padding(12, 12, 0, 0) };
    private readonly int[] _directionSources = new int[4];
    private Panel? _bottomPanel;
    private FlowLayoutPanel? _fingerPanel;
    private bool _fingerVisible;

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
        _fingerPanel.Controls.Add(_fingerHelp);
        _fingerPad.FingerHeld += down =>
        {
            if (_controls.HasFinger)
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
            _controls.SetDirection(Machine, direction, _directionSources[direction] != 0);
            _motion?.SetDirection(direction, _directionSources[direction] != 0);
            if (_rotary is not null)
            {
                _rotary.Direction = (_directionSources[1] != 0 ? 1 : 0) - (_directionSources[0] != 0 ? 1 : 0);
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
        ConfigureControls();
    }

    private void SelectControls(string selection)
    {
        WithPausedSelection(() =>
        {
            byte[] game = _session is not null ? File.ReadAllBytes(_options.GamePath) : [];
            HandheldControls next = _profiles.Resolve(game, selection);
            bool restart = _session is not null && !_controls.Definition.HasSameHardware(next.Definition);
            ReleaseInputs();
            _options = _options.WithControls(selection);
            if (restart)
            {
                Machine.Reset();
                _nextSave = 900;
                _initialFrame = 0;
                _statusFrame = 0;
            }
            ConfigureControls();
            if (_session is not null)
            {
                _presentedFrame = -1;
                _display.Present(Machine.Pixels, Machine.PixelWidth, Machine.PixelHeight);
                UpdateStatus();
            }
        });
    }

    private void ConfigureControls()
    {
        lock (_emulation.Gate)
        {
            byte[] game = _session is not null && File.Exists(_options.GamePath)
                ? File.ReadAllBytes(_options.GamePath) : [];
            _controls = _profiles.Resolve(game, _options.Controls);
            if (_session is not null)
            {
                _controls.ConfigureHardware(Machine);
            }
            ConfigureSwordControls();
            ConfigureMotionControls();
            ConfigureSelectorControls();
            foreach ((string key, ToolStripMenuItem item) in _controlsItems)
            {
                item.Checked = key.Equals(_options.Controls, StringComparison.OrdinalIgnoreCase);
            }
            for (int index = 0; index < _gameButtons.Count; index++)
            {
                GameButton button = _gameButtons[index];
                button.Visible = index < _controls.ButtonCount;
                if (button.Visible)
                {
                    string label = _controls.ButtonLabel(index);
                    button.Text = $"{label} · {_bindings.Describe("button." + _controls.ButtonId(index))}";
                    button.Width = Math.Max(_controls.HasMicrophone ? 80 : 104,
                        TextRenderer.MeasureText(button.Text, button.Font).Width + 24);
                }
            }
            if (_controls.HasFinger)
            {
                _gameButtons[3].Visible = true;
                _gameButtons[3].Text = $"Finger · {_bindings.Describe("finger.contact")}";
            }
            _microphoneButton.Visible = _controls.HasMicrophone;
            _microphoneButton.Text = $"Tap · {_bindings.Describe("microphone")}";
            _microphoneButton.Width = 80;
            _fingerHelp.Text = $"Drag here, or hold {_bindings.Describe("finger.contact")} and use direction keys.\n"
                + $"Hold contact + {_bindings.Describe("direction.up")} at a doorway to enter.\n"
                + "Release your finger to use the primary buttons.";
            _fingerPad.AccessibleName = _controls.HasFinger ? "Finger joystick" : "Joystick";
            if (!_controls.HasFinger && _controls.HasDirections)
            {
                _fingerHelp.Text = "Drag here, or use the direction keys.\n"
                    + $"Left: {_bindings.Describe("direction.left")} · Right: {_bindings.Describe("direction.right")}\n"
                    + $"Up: {_bindings.Describe("direction.up")} · Down: {_bindings.Describe("direction.down")}";
            }
            if (_controls.HasMotion)
            {
                _fingerPad.AccessibleName = "Tilt controller";
                _fingerHelp.Text = "Drag here or use arrow keys to tilt.\n"
                    + "Release directions to hold the device still.\n"
                    + "Use Shake and Throw for motion gestures.";
            }
            else if (_controls.HasRotary)
            {
                _fingerPad.AccessibleName = "Crank controller";
                _fingerHelp.Text = "Hold Left or Right, or drag horizontally,\n"
                    + "to turn the crank. Release to stop.";
            }
            if (_fingerPanel is not null && _bottomPanel is not null)
            {
                bool show = _controls.HasDirections || _controls.HasSword || _controls.HasSelector;
                _fingerPanel.Visible = _controls.HasDirections;
                _bottomPanel.Height = show ? 206 : 112;
                if (_controls.HasMotion)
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
                if (_controls.Definition.Display.Width > 128 || _controls.Definition.Display.Height > 128)
                {
                    ClientSize = new Size(
                        Math.Max(ClientSize.Width, _controls.Definition.Display.Width * 2 + 24),
                        Math.Max(ClientSize.Height, _controls.Definition.Display.Height * 2 + _bottomPanel.Height + 80));
                }
            }
            if (_controlHelp is not null)
            {
                _controlHelp.Text = _controls.Name + " · " + _controls.Definition.Help;
            }
        }
    }
}
