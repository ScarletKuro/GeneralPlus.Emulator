// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Desktop;

internal sealed partial class EmulatorWindow
{
    private FlowLayoutPanel? _selectorPanel;
    private readonly Label _selectorLabel = new() { AutoSize = true, Padding = new Padding(0, 7, 0, 0) };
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
            Visible = false
        };
        _selectorPanel.Controls.AddRange([_selectorLabel, _selector]);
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
        _selectorPanel.Visible = _controls.HasSelector;
        _selector.Items.Clear();
        if (_controls.Definition.Selector is SelectorProfile profile)
        {
            _selectorLabel.Text = profile.Name + ":";
            _selector.Items.AddRange(profile.Choices.Select(choice => (object)choice.Name).ToArray());
            _selector.SelectedIndex = 0;
        }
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
            int value = profile.Choices[index].Value;
            for (int bit = 0; bit < profile.Pins.Length; bit++)
            {
                InputSignal pin = profile.Pins[bit];
                bool active = (value & (1 << bit)) != 0;
                bool high = pin.ActiveLow!.Value ? !active : active;
                Machine.SetInputDefault(pin.Port![0] - 'A', pin.Bit!.Value, high);
            }
        }
    }
}
