// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Desktop;

internal sealed partial class EmulatorWindow
{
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
        _swordPanel.Visible = _controls.Definition.Sword is not null;
        if (_session is not null && _controls.Definition.Sword is SwordProfile profile)
        {
            _swordSelection.Items.Clear();
            _swordSelection.Items.AddRange(profile.Identities.Select(identity => (object)identity.Name).ToArray());
            _swordSelection.SelectedIndex = 0;
            _swordDepth.Maximum = profile.MaximumDepth;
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
        // Device inputs exist only with a running session, and have a sword only on sword boards.
        if (_deviceInputs?.Sword is not { } sword)
        {
            return;
        }
        _swordSelection.Enabled = !_paused && sword.CanChangeSword;
        if (!_swordSelection.DroppedDown && _swordSelection.SelectedIndex != sword.Sword - 1)
        {
            _swordSelection.SelectedIndex = sword.Sword - 1;
        }
        _swordDepth.Value = sword.TargetDepth;
        _swordPosition.Text = $"Depth {sword.Depth}/{sword.MaximumDepth}";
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
        if (_deviceInputs is not { Sword: { } sword } inputs)
        {
            return false;
        }
        if (action.StartsWith("sword.select.", StringComparison.Ordinal))
        {
            int identity = action[^1] - '0';
            if (inputs.TrySelectSword(identity))
            {
                _swordSelection.SelectedIndex = identity - 1;
            }
        }
        else if (action is "sword.increase" or "sword.decrease")
        {
            inputs.MoveSword(sword.TargetDepth + (action == "sword.increase" ? 1 : -1));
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
            if (_deviceInputs is { Sword: not null } inputs)
            {
                inputs.TrySelectSword(sword);
            }
        }
    }

    private void SetSwordDepth(int depth)
    {
        lock (_emulation.Gate)
        {
            if (_deviceInputs is { Sword: not null } inputs)
            {
                inputs.MoveSword(depth);
            }
        }
    }
}
