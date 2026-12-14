// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Desktop;

internal sealed partial class EmulatorWindow
{
    private FlowLayoutPanel? _selectorPanel;
    private readonly Label _selectorLabel = new() { AutoSize = true };
    private readonly List<Button> _selectorMovement = [];
    private readonly ComboBox _selector = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        AccessibleName = "Accessory selection",
        Width = 180
    };

    private void InitializeSelectorControls(Panel bottom)
    {
        _selectorPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 94,
            Padding = new Padding(12, 12, 0, 0),
            WrapContents = false,
            Visible = false
        };
        var row = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 4,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        _selectorMovement.Add(CreateSelectorMovementButton("Pull out ↑", 2));
        _selectorMovement.Add(CreateSelectorMovementButton("Push in ↓", 3));
        row.Controls.AddRange([_selectorLabel, _selector, .. _selectorMovement]);
        foreach (Control control in row.Controls)
        {
            control.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            control.Margin = new Padding(0, 0, 8, 0);
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        }
        row.Layout += (_, _) =>
        {
            int height = row.Controls.Cast<Control>().Max(control => control.Height);
            foreach (Control control in row.Controls)
            {
                control.Margin = new Padding(0, (height - control.Height) / 2, 8, 0);
            }
        };
        _selectorPanel.Controls.Add(row);
        _selector.SelectedIndexChanged += (_, _) => SelectAccessory(_selector.SelectedIndex);
        _selector.DropDown += (_, _) =>
        {
            _menuActive = true;
            _keysDown.Clear();
            ReleaseInputs();
        };
        _selector.DropDownClosed += (_, _) => _menuActive = false;
        _sessionControls.Add(_selector);
        bottom.Controls.Add(_selectorPanel);
    }

    private void ConfigureSelectorControls()
    {
        if (_selectorPanel is null)
        {
            return;
        }
        _selectorPanel.Visible = _controls.Definition.Selector is not null;
        _selector.Items.Clear();
        if (_controls.Definition.Selector is SelectorProfile profile)
        {
            _selectorLabel.Text = $"{profile.Name}:";
            _selector.Items.AddRange(profile.Choices.Select(choice => (object)choice.Name).ToArray());
            _selector.SelectedIndex = 0;
            foreach (Button button in _selectorMovement)
            {
                button.Visible = profile.Encoder is not null;
            }
        }
    }

    private Button CreateSelectorMovementButton(string text, int direction)
    {
        var button = new Button { Text = text, AutoSize = true };
        button.MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                SetDirection(direction, 4, true);
            }
        };
        button.MouseUp += (_, _) => SetDirection(direction, 4, false);
        button.MouseLeave += (_, _) => SetDirection(direction, 4, false);
        _sessionControls.Add(button);
        return button;
    }

    private void SelectAccessory(int index)
    {
        lock (_emulation.Gate)
        {
            if (_session is null || _controls.Definition.Selector is not SelectorProfile profile
                || index < 0 || index >= profile.Choices.Length)
            {
                return;
            }
            if (_selector.SelectedIndex != index)
            {
                _selector.SelectedIndex = index;
            }
            _deviceInputs?.SelectAccessory(index);
        }
    }
}
