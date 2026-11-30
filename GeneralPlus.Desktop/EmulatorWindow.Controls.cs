// SPDX-License-Identifier: GPL-2.0-or-later

namespace GeneralPlus.Desktop;

internal sealed partial class EmulatorWindow
{
    private HandheldControls _controls = HandheldControls.Chiikawa;
    private readonly List<GameButton> _gameButtons = new();
    private readonly Dictionary<string, ToolStripMenuItem> _controlsItems = new();
    private Label? _controlHelp;
    private readonly FingerPad _fingerPad = new();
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
        _fingerPanel.Controls.Add(new Label
        {
            Text = "Drag here, or hold V and use the arrow keys.\n"
                + "Hold V + Up at a doorway to enter.\n"
                + "Release your finger to use A/B/C.",
            AutoSize = true,
            Padding = new Padding(12, 12, 0, 0)
        });
        _fingerPad.FingerHeld += down => SetInput(3, 8, down);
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
            SetDirectionCore(direction, source, down);
        }
    }

    private void SetDirectionCore(int direction, int source, bool down)
    {
        if (_session is null || !_controls.HasFinger)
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
    }

    private static int DirectionKey(Keys key)
    {
        return key switch
        {
            Keys.Left => 0,
            Keys.Right => 1,
            Keys.Up => 2,
            Keys.Down => 3,
            _ => -1
        };
    }

    private void InitializeControlsMenu(MenuStrip menu)
    {
        var controls = new ToolStripMenuItem("Controls");
        foreach ((string key, string name) in new[]
        {
            ("auto", "Automatic"),
            ("chiikawa", "Chiikawa"),
            ("punirunes", "Punirunes"),
            ("monster-ball", "Monster Ball"),
            ("kenshi-no-michi", "Kenshi no Michi")
        })
        {
            var item = new ToolStripMenuItem(name);
            item.Click += (_, _) =>
            {
                ReleaseInputs();
                _options = _options.WithControls(key);
                ConfigureControls();
            };
            controls.DropDownItems.Add(item);
            _controlsItems.Add(key, item);
        }
        menu.Items.Add(controls);
        ConfigureControls();
    }

    private void ConfigureControls()
    {
        lock (_emulation.Gate)
        {
            ConfigureControlsCore();
        }
    }

    private void ConfigureControlsCore()
    {
        byte[] game = _session is not null && File.Exists(_options.GamePath)
            ? File.ReadAllBytes(_options.GamePath)
            : [];
        _controls = HandheldControls.Resolve(game, _options.Controls);
        if (_session is not null)
        {
            Array.Fill(Machine.Buttons, ushort.MaxValue);
            _controls.Release(Machine);
        }
        ConfigureSwordControls();
        foreach ((string key, ToolStripMenuItem item) in _controlsItems)
        {
            item.Checked = key == _options.Controls;
        }
        for (int index = 0; index < _gameButtons.Count; index++)
        {
            _gameButtons[index].Visible = true;
            _gameButtons[index].Width = _controls == HandheldControls.MonsterBall ? 80 : 104;
        }
        _microphoneButton.Visible = _controls == HandheldControls.MonsterBall;
        _microphoneButton.Width = 80;
        _gameButtons[3].Text = _controls.HasFinger ? "Finger · V" : "Extra · V";
        _gameButtons[0].Text = _controls.HasFinger ? "A / Next · Z" : "Left · Z";
        _gameButtons[1].Text = _controls.HasFinger ? "B / OK · X" : "Center · X";
        _gameButtons[2].Text = _controls.HasFinger ? "C / Back · C" : "Right · C";
        if (_controls == HandheldControls.MonsterBall)
        {
            _gameButtons[0].Text = "Left · Z";
            _gameButtons[1].Text = "OK · X";
            _gameButtons[2].Text = "Right · C";
            _gameButtons[3].Text = "Close · V";
        }
        if (_controls == HandheldControls.KenshiNoMichi)
        {
            _gameButtons[1].Text = "OK / Power · X";
            _gameButtons[1].Width = 132;
            _gameButtons[3].Visible = false;
        }
        if (_fingerPanel is not null && _bottomPanel is not null)
        {
            bool show = _controls.HasFinger || _controls == HandheldControls.KenshiNoMichi;
            _fingerPanel.Visible = _controls.HasFinger;
            _bottomPanel.Height = show ? 206 : 112;
            if (_fingerVisible != show)
            {
                int delta = show ? 94 : -94;
                var size = new Size(ClientSize.Width, ClientSize.Height + delta);
                MinimumSize = new Size(MinimumSize.Width, MinimumSize.Height + delta);
                ClientSize = size;
                _fingerVisible = show;
            }
        }
        if (_controlHelp is not null)
        {
            _controlHelp.Text = _controls.Name switch
            {
                "Punirunes" => "Punirunes · Z selects · X confirms (hold to wake) · C goes back · Ctrl+S saves",
                "Monster Ball" => "Z/C select · X OK (hold to back/wake) · V closes lid · B tap/blow",
                "Kenshi no Michi" => "X power/OK · Z/C select · V sword · Up/Down depth · Ctrl+S saves",
                _ => "Hold X for 2–3 seconds to wake · Space pauses · F5 cold boots · Ctrl+S saves · M mutes"
            };
        }
    }
}
