// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Desktop;

// The cards of a board with a barcode reader: one list per property and a swipe button.
internal sealed partial class EmulatorWindow
{
    private const int BarcodePanelHeight = 64;
    private readonly List<ComboBox> _barcodeFields = [];
    private readonly Button _barcodeSwipe = new() { AutoSize = true };
    private FlowLayoutPanel? _barcodePanel;
    private BarcodeReaderProfile? _barcodeShown;

    private void InitializeBarcodeControls(Panel bottom)
    {
        _barcodePanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = BarcodePanelHeight,
            Padding = new Padding(10, 3, 0, 0),
            WrapContents = false,
            Visible = false
        };
        _barcodeSwipe.Margin = new Padding(6, 20, 0, 0);
        _barcodeSwipe.Click += (_, _) => SwipeBarcode();
        _sessionControls.Add(_barcodeSwipe);
        bottom.Controls.Add(_barcodePanel);
    }

    private void ConfigureBarcodeControls()
    {
        BarcodeReaderProfile? reader = _controls.BarcodeReader;
        if (_barcodePanel is null || ReferenceEquals(reader, _barcodeShown))
        {
            return;
        }
        int change = (reader is null ? 0 : BarcodePanelHeight) - (_barcodeShown is null ? 0 : BarcodePanelHeight);
        _barcodeShown = reader;
        RemoveBarcodeFields();
        _barcodePanel.Visible = reader is not null;
        if (reader is not null)
        {
            foreach (BarcodeField property in reader.Fields)
            {
                _barcodePanel.Controls.Add(CreateBarcodeField(property));
            }
            _barcodePanel.Controls.Add(_barcodeSwipe);
            _barcodeSwipe.Text = $"Swipe {reader.Name.ToLowerInvariant()}";
        }
        MinimumSize = new Size(MinimumSize.Width, MinimumSize.Height + change);
        ClientSize = new Size(ClientSize.Width, ClientSize.Height + change);
    }

    private void RemoveBarcodeFields()
    {
        _barcodePanel?.Controls.Remove(_barcodeSwipe);
        foreach (ComboBox field in _barcodeFields)
        {
            _sessionControls.Remove(field);
            field.Parent?.Dispose();
        }
        _barcodeFields.Clear();
    }

    private FlowLayoutPanel CreateBarcodeField(BarcodeField property)
    {
        var options = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = property.Name,
            Enabled = _session is not null,
            Margin = Padding.Empty
        };
        options.Items.AddRange([.. property.Options]);
        options.SelectedIndex = 0;
        options.Width = property.Options.Max(option => TextRenderer.MeasureText(option, options.Font).Width)
            + SystemInformation.VerticalScrollBarWidth + 10;
        options.DropDown += (_, _) =>
        {
            _menuActive = true;
            _keysDown.Clear();
            ReleaseInputs();
        };
        options.DropDownClosed += (_, _) => _menuActive = false;
        _barcodeFields.Add(options);
        _sessionControls.Add(options);
        var column = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Margin = new Padding(0, 0, 6, 0)
        };
        column.Controls.Add(new Label { Text = property.Name, AutoSize = true, Margin = Padding.Empty });
        column.Controls.Add(options);
        return column;
    }

    private void SwipeBarcode()
    {
        lock (_emulation.Gate)
        {
            if (_controls.BarcodeReader is { } reader && !_paused)
            {
                _deviceInputs?.TrySwipeBarcode(reader.CardNumber([.. _barcodeFields.Select(field => field.SelectedIndex)]));
            }
        }
    }
}
