// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Desktop;

internal sealed partial class EmulatorWindow
{
    // A rocker on one axis, shown instead of the joystick pad: its two ends, held like buttons.
    private readonly FlowLayoutPanel _rocker = new()
    {
        AutoSize = true,
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        Margin = new Padding(0, 0, 12, 0),
        Visible = false
    };
    private readonly GameButton[] _rockerEnds = [new("▲"), new("▼")];

    private void InitializeRocker(FlowLayoutPanel panel)
    {
        for (int end = 0; end < _rockerEnds.Length; end++)
        {
            int index = end;
            GameButton button = _rockerEnds[end];
            button.Margin = new Padding(0, end == 0 ? 0 : 2, 0, 0);
            button.Held += down => SetDirection(RockerDirection(index), 2, down);
            _rocker.Controls.Add(button);
            _sessionControls.Add(button);
        }
        panel.Controls.Add(_rocker);
        panel.Controls.SetChildIndex(_rocker, 0);
    }

    private bool IsRocker()
    {
        return _controls.Kind == ControlKind.Joystick && (_controls.VerticalOnly || _controls.HorizontalOnly);
    }

    // The first end is up or left, the second down or right.
    private int RockerDirection(int end)
    {
        return (_controls.VerticalOnly ? 2 : 0) + end;
    }

    // The visible game buttons and rocker ends share the widest label's width, so
    // none stands out from its neighbours.
    private void UniformButtonWidths()
    {
        bool rocker = IsRocker();
        GameButton[] visible =
        [
            .. _gameButtons.Where((_, index) => index < _controls.ButtonCount || (index == 3 && _controls.Finger is not null)),
            .. _rockerEnds.Where(_ => rocker)
        ];
        if (visible.Length == 0)
        {
            return;
        }
        int width = visible.Max(button => TextRenderer.MeasureText(button.Text, button.Font).Width + 24);
        width = Math.Max(_controls.Microphone is not null ? 80 : 104, width);
        foreach (GameButton button in visible)
        {
            button.Width = width;
        }
    }

    private void ConfigureRocker()
    {
        bool rocker = IsRocker();
        _rocker.Visible = rocker;
        _rocker.FlowDirection = _controls.HorizontalOnly ? FlowDirection.LeftToRight : FlowDirection.TopDown;
        if (!rocker)
        {
            return;
        }
        _fingerPad.Visible = false;
        string[] arrows = _controls.VerticalOnly ? ["▲", "▼"] : ["◀", "▶"];
        string[] actions = _controls.VerticalOnly ? ["direction.up", "direction.down"] : ["direction.left", "direction.right"];
        for (int end = 0; end < _rockerEnds.Length; end++)
        {
            GameButton button = _rockerEnds[end];
            button.Text = $"{arrows[end]} {_controls.DirectionLabel(RockerDirection(end))} · {_bindings.Describe(actions[end])}";
            button.Margin = _controls.VerticalOnly
                ? new Padding(0, end == 0 ? 0 : 2, 0, 0)
                : new Padding(end == 0 ? 0 : 2, 0, 0, 0);
        }
        UniformButtonWidths();
        _fingerHelp.Text = $"Hold either end of the rocker, or use {_bindings.Describe(actions[0])} / {_bindings.Describe(actions[1])}.";
    }
}
