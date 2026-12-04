// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Desktop;

internal sealed partial class EmulatorWindow
{
    private SwordInput? _sword;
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
        AccessibleName = "Sword insertion depth",
        TickFrequency = 6,
        Width = 160,
        Height = 36
    };
    private readonly Label _swordPosition = new() { AutoSize = true };
    private readonly Label _swordHelp = new() { AutoSize = true };

    private void InitializeSwordControls(Panel bottom)
    {
        _swordPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 94,
            Padding = new Padding(10, 3, 0, 0),
            Visible = false
        };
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
        insert.Click += (_, _) => SetSwordDepth(_controls.Definition.Sword?.MaximumDepth ?? 0);
        withdraw.Click += (_, _) => SetSwordDepth(0);
        _swordPanel.Controls.AddRange([_swordSelection, _swordDepth, insert, withdraw, _swordPosition]);
        _swordPanel.Controls.Add(_swordHelp);
        _sessionControls.AddRange([_swordSelection, _swordDepth, insert, withdraw]);
        bottom.Controls.Add(_swordPanel);
    }

    private void ConfigureSwordControls()
    {
        if (_swordPanel is null)
        {
            return;
        }
        bool active = _controls.HasSword;
        _swordPanel.Visible = active;
        _sword = null;
        if (_session is not null)
        {
            if (active)
            {
                SwordProfile profile = _controls.Definition.Sword!;
                _sword = _deviceInputs!.Sword!;
                _swordSelection.Items.Clear();
                _swordSelection.Items.AddRange(profile.Identities.Select(identity => (object)identity.Name).ToArray());
                _swordSelection.SelectedIndex = 0;
                _swordDepth.Maximum = profile.MaximumDepth;
                _sword.Reset(Machine);
            }
        }
        _swordHelp.Text = $"Select a sword while withdrawn · Hold {_bindings.Describe("sword.hold")} to insert, release to withdraw\n"
            + $"Drag the depth slider or use {_bindings.Describe("sword.increase")} / {_bindings.Describe("sword.decrease")} for partial insertion.";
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
        if (!_controls.HasSword || _sword is null)
        {
            return;
        }
        _swordSelection.Enabled = _session is not null && !_paused && _sword.CanChangeSword;
        if (!_swordSelection.DroppedDown && _swordSelection.SelectedIndex != _sword.Sword - 1)
        {
            _swordSelection.SelectedIndex = _sword.Sword - 1;
        }
        _swordDepth.Value = _sword.TargetDepth;
        _swordPosition.Text = $"Depth {_sword.Depth}/{_sword.MaximumDepth}";
    }

    private bool HandleSwordAction(string action)
    {
        lock (_emulation.Gate)
        {
            return HandleSwordActionCore(action);
        }
    }

    private bool HandleSwordActionCore(string action)
    {
        if (!_controls.HasSword || _sword is null)
        {
            return false;
        }
        if (action.StartsWith("sword.select.", StringComparison.Ordinal))
        {
            int sword = action[^1] - '0';
            if (_sword.CanChangeSword && sword >= 1 && sword <= _controls.Definition.Sword!.Identities.Length)
            {
                _deviceInputs!.Apply(new InputCommand("sword.select", sword));
                _swordSelection.SelectedIndex = sword - 1;
            }
        }
        else if (action is "sword.increase" or "sword.decrease")
        {
            _deviceInputs!.Apply(new InputCommand("sword.depth",
                Math.Clamp(_sword.TargetDepth + (action == "sword.increase" ? 1 : -1), 0, _sword.MaximumDepth)));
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
            if (_sword is not null && _sword.CanChangeSword && sword >= 1 && sword <= _controls.Definition.Sword!.Identities.Length)
            {
                _deviceInputs!.Apply(new InputCommand("sword.select", sword));
            }
        }
    }

    private void SetSwordDepth(int depth)
    {
        lock (_emulation.Gate)
        {
            if (_sword is not null)
            {
                _deviceInputs!.Apply(new InputCommand("sword.depth", depth));
            }
        }
    }
}
