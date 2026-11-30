// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Desktop;

internal sealed partial class EmulatorWindow
{
    private readonly KenshiSwordInput _sword = new();
    private FlowLayoutPanel? _swordPanel;
    private readonly ComboBox _swordSelection = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        AccessibleName = "Sword type",
        Width = 120
    };
    private readonly TrackBar _swordDepth = new()
    {
        Minimum = 0,
        Maximum = KenshiSwordInput.MaximumDepth,
        AccessibleName = "Sword insertion depth",
        TickFrequency = 6,
        Width = 160,
        Height = 36
    };
    private readonly Label _swordPosition = new() { AutoSize = true };

    private void InitializeSwordControls(Panel bottom)
    {
        _swordPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 94,
            Padding = new Padding(10, 3, 0, 0),
            Visible = false
        };
        _swordSelection.Items.AddRange(["Tanjiro", "Zenitsu", "Inosuke"]);
        _swordSelection.SelectedIndex = 0;
        _swordSelection.SelectedIndexChanged += (_, _) => SelectSword(_swordSelection.SelectedIndex + 1);
        _swordSelection.DropDown += (_, _) =>
        {
            _menuActive = true;
            _keysDown.Clear();
            ReleaseInputs();
        };
        _swordSelection.DropDownClosed += (_, _) => _menuActive = false;
        _swordDepth.ValueChanged += (_, _) => SetSwordDepth(_swordDepth.Value);
        var insert = new Button { Text = "Insert", AutoSize = true };
        var withdraw = new Button { Text = "Withdraw", AutoSize = true };
        insert.Click += (_, _) => SetSwordDepth(KenshiSwordInput.MaximumDepth);
        withdraw.Click += (_, _) => SetSwordDepth(0);
        _swordPanel.Controls.AddRange([_swordSelection, _swordDepth, insert, withdraw, _swordPosition]);
        _swordPanel.Controls.Add(new Label
        {
            Text = "1/2/3 select a sword when out · Hold V to insert, release to withdraw\n"
                + "Drag the depth slider or use Up/Down for partial insertion.",
            AutoSize = true
        });
        _sessionControls.AddRange([_swordSelection, _swordDepth, insert, withdraw]);
        bottom.Controls.Add(_swordPanel);
    }

    private void ConfigureSwordControls()
    {
        if (_swordPanel is null)
        {
            return;
        }
        bool active = _controls == HandheldControls.KenshiNoMichi;
        _swordPanel.Visible = active;
        if (_session is not null)
        {
            Machine.SampleInputs = null;
            if (active)
            {
                _sword.Reset(Machine);
                Machine.SampleInputs = cycles => _sword.Sample(Machine, cycles);
            }
        }
        UpdateSwordControls();
    }

    private void UpdateSwordControls()
    {
        lock (_emulation.Gate)
        {
            UpdateSwordControlsCore();
        }
    }

    private void UpdateSwordControlsCore()
    {
        if (_controls != HandheldControls.KenshiNoMichi)
        {
            return;
        }
        _swordSelection.Enabled = _session is not null && !_paused && _sword.CanChangeSword;
        if (!_swordSelection.DroppedDown && _swordSelection.SelectedIndex != _sword.Sword - 1)
        {
            _swordSelection.SelectedIndex = _sword.Sword - 1;
        }
        _swordDepth.Value = _sword.TargetDepth;
        _swordPosition.Text = $"Depth {_sword.Depth}/{KenshiSwordInput.MaximumDepth}";
    }

    private bool HandleSwordKey(Keys key)
    {
        lock (_emulation.Gate)
        {
            return HandleSwordKeyCore(key);
        }
    }

    private bool HandleSwordKeyCore(Keys key)
    {
        if (_controls != HandheldControls.KenshiNoMichi)
        {
            return false;
        }
        if (key >= Keys.D1 && key <= Keys.D3)
        {
            int sword = key - Keys.D1 + 1;
            if (_sword.SelectSword(sword))
            {
                _swordSelection.SelectedIndex = sword - 1;
            }
        }
        else if (key == Keys.Up || key == Keys.Down)
        {
            _sword.MoveTo(_sword.TargetDepth + (key == Keys.Up ? 1 : -1));
        }
        else
        {
            return false;
        }
        UpdateSwordControls();
        return true;
    }

    private void SelectSword(int sword)
    {
        lock (_emulation.Gate)
        {
            _sword.SelectSword(sword);
        }
    }

    private void SetSwordDepth(int depth)
    {
        lock (_emulation.Gate)
        {
            _sword.MoveTo(depth);
        }
    }
}
