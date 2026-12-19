// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Desktop;

internal sealed partial class EmulatorWindow
{
    private FlowLayoutPanel? _selectorPanel;
    private bool _updatingSelector;
    private readonly Label _selectorLabel = new() { AutoSize = true };
    private readonly List<Button> _selectorMovement = [];
    private readonly CheckBox _selectorToggle = new()
    {
        Appearance = Appearance.Button,
        Width = 104,
        Height = 36,
        Margin = new Padding(6),
        TextAlign = ContentAlignment.MiddleCenter,
        Visible = false
    };
    private readonly ComboBox _selector = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        AccessibleName = "Accessory selection",
        Width = 180,
        DrawMode = DrawMode.OwnerDrawFixed,
        ItemHeight = 34,
        MaxDropDownItems = 10
    };

    private void InitializeSelectorControls(Panel bottom, Panel buttons)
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
        _selector.DrawItem += DrawAccessory;
        _selectorToggle.CheckedChanged += (_, _) => SelectAccessory(_selectorToggle.Checked ? 1 : 0);
        _selector.DropDown += (_, _) =>
        {
            _menuActive = true;
            _keysDown.Clear();
            ReleaseInputs();
        };
        _selector.DropDownClosed += (_, _) => _menuActive = false;
        _sessionControls.Add(_selector);
        _sessionControls.Add(_selectorToggle);
        buttons.Controls.Add(_selectorToggle);
        bottom.Controls.Add(_selectorPanel);
    }

    private void ConfigureSelectorControls()
    {
        if (_selectorPanel is null)
        {
            return;
        }
        _updatingSelector = true;
        try
        {
            _selectorPanel.Visible = false;
            _selectorToggle.Visible = false;
            _selector.Items.Clear();
            if (_controls.Selector is SelectorProfile profile)
            {
                bool toggle = profile.Encoder is null && profile.Choices.Length == 2;
                _selectorPanel.Visible = !toggle;
                _selectorToggle.Visible = toggle;
                if (toggle)
                {
                    UpdateSelectorToggle(profile, 0);
                }
                else
                {
                    _selectorLabel.Text = $"{profile.Name}:";
                    _selector.Items.AddRange(profile.Choices.Select(choice => (object)Describe(choice)).ToArray());
                    _selector.Width = profile.Choices.Any(choice => choice.Detail is not null) ? 260 : 180;
                    _selector.SelectedIndex = 0;
                }
                foreach (Button button in _selectorMovement)
                {
                    button.Visible = profile.Encoder is not null;
                }
            }
        }
        finally
        {
            _updatingSelector = false;
        }
        SelectAccessory(0);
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
            if (_updatingSelector || _session is null || _controls.Selector is not SelectorProfile profile
                || index < 0 || index >= profile.Choices.Length)
            {
                return;
            }
            _updatingSelector = true;
            try
            {
                if (profile.Encoder is null && profile.Choices.Length == 2)
                {
                    UpdateSelectorToggle(profile, index);
                }
                else
                {
                    _selector.SelectedIndex = index;
                }
            }
            finally
            {
                _updatingSelector = false;
            }
            _deviceInputs?.SelectAccessory(index);
        }
    }

    private static string Describe(SelectorChoice choice)
    {
        return choice.Detail is { } detail ? $"{choice.Name} · {detail}" : choice.Name;
    }

    // Each accessory with its colour as a small gem, its name, and its detail in grey.
    private void DrawAccessory(object? sender, DrawItemEventArgs e)
    {
        e.DrawBackground();
        if (e.Index < 0 || _controls.Selector is not SelectorProfile profile || e.Index >= profile.Choices.Length)
        {
            return;
        }
        SelectorChoice choice = profile.Choices[e.Index];
        Graphics graphics = e.Graphics;
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        Rectangle bounds = e.Bounds;
        int size = Math.Min(20, bounds.Height - 8);
        var gem = new Rectangle(bounds.X + 6, bounds.Y + (bounds.Height - size) / 2, size, size);
        Point[] outline =
        [
            new(gem.X + size * 9 / 32, gem.Y + size * 5 / 32),
            new(gem.X + size * 23 / 32, gem.Y + size * 5 / 32),
            new(gem.X + size * 29 / 32, gem.Y + size * 12 / 32),
            new(gem.X + size / 2, gem.Y + size * 28 / 32),
            new(gem.X + size * 3 / 32, gem.Y + size * 12 / 32)
        ];
        if (choice.Value != 0)
        {
            Color color = choice.Color is { } hex ? ColorTranslator.FromHtml(hex) : SystemColors.Highlight;
            using var fill = new SolidBrush(color);
            using var edge = new Pen(ControlPaint.Dark(color), 1);
            graphics.FillPolygon(fill, outline);
            graphics.DrawPolygon(edge, outline);
        }
        else
        {
            using var empty = new Pen(SystemColors.GrayText, 1) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
            graphics.DrawPolygon(empty, outline);
        }
        Color text = (e.State & DrawItemState.Selected) != 0 ? SystemColors.HighlightText : e.ForeColor;
        Font font = e.Font ?? _selector.Font;
        int left = gem.Right + 8;
        if (choice.Detail is { } detail)
        {
            using var small = new Font(font.FontFamily, font.Size * 0.85f);
            TextRenderer.DrawText(graphics, choice.Name, font, new Point(left, bounds.Y + 2), text);
            TextRenderer.DrawText(graphics, detail, small, new Point(left, bounds.Y + bounds.Height / 2),
                (e.State & DrawItemState.Selected) != 0 ? text : SystemColors.GrayText);
        }
        else
        {
            TextRenderer.DrawText(graphics, choice.Name, font, new Rectangle(left, bounds.Y, bounds.Right - left, bounds.Height),
                text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        }
        e.DrawFocusRectangle();
    }

    private void UpdateSelectorToggle(SelectorProfile profile, int index)
    {
        if (profile.Encoder is null && profile.Choices.Length == 2)
        {
            _selectorToggle.Checked = index == 1;
            _selectorToggle.Text = profile.Name;
            _selectorToggle.AccessibleName = $"{profile.Name}: {profile.Choices[index].Name}";
            _selectorToggle.AccessibleDescription = $"Switch {profile.Name} to {profile.Choices[1 - index].Name}";
        }
    }
}
