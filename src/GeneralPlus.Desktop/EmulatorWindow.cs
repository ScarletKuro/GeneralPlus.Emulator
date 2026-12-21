// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using BootMode = GeneralPlus.Core.Chips.Gpl951.BootMode;

namespace GeneralPlus.Desktop;

internal sealed partial class EmulatorWindow : Form
{
    private DesktopOptions _options;
    private DeviceSession? _session;
    private DesktopSaveLock? _saveLock;
    private readonly GameDisplay _display = new();
    private readonly System.Windows.Forms.Timer _timer = new()
    {
        Interval = 8
    };
    private readonly Label _status = new()
    {
        AutoSize = true,
        Padding = new Padding(10, 8, 4, 8)
    };
    private readonly Button _pause = new()
    {
        Text = "Pause",
        AutoSize = true
    };
    private readonly CheckBox _mute = new()
    {
        Text = "Mute",
        AutoSize = true,
        Padding = new Padding(8, 6, 0, 0)
    };
    private readonly TrackBar _volume = new()
    {
        Minimum = 0,
        Maximum = 100,
        TickFrequency = 25,
        Width = 110,
        Height = 30
    };
    private readonly HashSet<Keys> _keysDown = new();
    private readonly int[] _inputSources = new int[4];
    private AudioPlayer? _audio;
    private bool _paused;
    private bool _started;
    private bool _restored;
    private bool _savedOnClose;
    private string? _audioError;
    private ulong _nextSave;
    private int _framesRun;
    private ulong _initialFrame;

    public int ExitCode { get; private set; }

    private IMachine Machine
    {
        get
        {
            return _session?.Machine ?? throw new InvalidOperationException("No game ROM is loaded.");
        }
    }

    public EmulatorWindow(DesktopOptions options)
    {
        _emulation = new EmulationLoop(RunEmulationFrame, EmulationFailed);
        _options = options;
        _profiles = DeviceProfileCatalog.LoadDirectory(options.ProfilesPath);
        _bindings = KeyboardBindings.Load(options.BindingsPath);
        _controls = _profiles.Fallback;
        _menuSaveDirectory = options.SavePath is null ? null : Path.GetDirectoryName(Path.GetFullPath(options.SavePath));
        ClientSize = new Size(600, 714);
        MinimumSize = new Size(480, 594);
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;
        Font = new Font("Segoe UI", 10);

        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 44,
            Padding = new Padding(8, 6, 0, 0)
        };
        var save = new Button
        {
            Text = "Save",
            AutoSize = true,
            Enabled = options.SavePath is not null
        };
        var reset = new Button
        {
            Text = "Cold boot",
            AutoSize = true
        };
        _saveButton = save;
        _sessionControls.AddRange([_pause, reset]);
        toolbar.Controls.AddRange([_pause, save, reset, _mute, _volume]);
        _volume.Value = options.Volume;
        _mute.Checked = options.Muted;

        var bottom = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 112
        };
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 50,
            WrapContents = false
        };
        string[] names = ["A", "B", "C", "D"];
        for (int index = 0; index < names.Length; index++)
        {
            int button = index;
            var control = new GameButton(names[index]);
            _gameButtons.Add(control);
            control.Held += down => SetInput(button, 2, down);
            _sessionControls.Add(control);
            buttons.Controls.Add(control);
        }
        var help = new Label
        {
            Text = "Select a device profile to configure its controls.",
            Dock = DockStyle.Bottom,
            Height = 30,
            Padding = new Padding(10, 3, 0, 0),
            Font = new Font("Segoe UI", 9)
        };
        InitializeMicrophoneControl(buttons);
        InitializeMotionControls(buttons);
        _controlHelp = help;
        InitializeFingerControls(bottom);
        InitializeSwordControls(bottom);
        InitializeSelectorControls(bottom, buttons);
        InitializeBarcodeControls(bottom);
        _status.Dock = DockStyle.Bottom;
        bottom.Controls.Add(buttons);
        bottom.Controls.Add(_status);
        bottom.Controls.Add(help);
        Controls.Add(_display);
        Controls.Add(bottom);
        Controls.Add(toolbar);
        InitializeMenu();

        _pause.Click += (_, _) => SetPaused(!_paused);
        save.Click += (_, _) => SaveFromControl();
        reset.Click += (_, _) => ColdBoot();
        _mute.CheckedChanged += (_, _) => UpdateVolume();
        _volume.ValueChanged += (_, _) => UpdateVolume();
        _timer.Tick += (_, _) => TickFrame();
        Deactivate += (_, _) =>
        {
            _keysDown.Clear();
            ReleaseInputs();
        };
        _display.Present(Enumerable.Repeat(0xff000000u, 128 * 128).ToArray());
        UpdateSessionControls();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        try
        {
            if (File.Exists(_options.GamePath)
                && (LoaderFor(_options.GamePath, _options.BootMode) == BootMode.Independent || File.Exists(_options.BootPath)))
            {
                StartSession();
            }
            else
            {
                UpdateStatus();
            }
        }
        catch (Exception exception)
        {
            ExitCode = 1;
            MessageBox.Show(this, exception.Message, "Cannot start session", MessageBoxButtons.OK, MessageBoxIcon.Error);
            _status.Text = "Open a ROM or choose a different boot mode from the menu.";
        }
    }

    private void TickFrame()
    {
        if (!_started)
        {
            return;
        }
        lock (_emulation.Gate)
        {
            if (_presentedFrame == _framesRun)
            {
                return;
            }
            _presentedFrame = _framesRun;
            _display.Present(Machine.Pixels, Machine.PixelWidth, Machine.PixelHeight);
            if (_screenSize.Width != Machine.PixelWidth || _screenSize.Height != Machine.PixelHeight)
            {
                FitScreen();
            }
            UpdateSwordControls();
            if (_framesRun - _statusFrame >= 15)
            {
                _statusFrame = _framesRun;
                UpdateStatus();
            }
        }
    }

    private void SetPaused(bool paused)
    {
        lock (_emulation.Gate)
        {
            _emulation.SetPaused(paused);
            _paused = paused;
            ReleaseInputs();
            _audio?.Clear();
        }
        _pause.Text = paused ? "Resume" : "Pause";
        UpdateStatus();
    }

    private void UpdateVolume()
    {
        _audio?.SetVolume(_volume.Value, _mute.Checked);
    }

    private void UpdateStatus()
    {
        if (_session is null)
        {
            _status.Text = "File → Open ROM… to begin. Choose a boot mode from the top menu.";
            return;
        }
        string state = "Running";
        if (_paused)
        {
            state = "Paused";
        }
        else if (Machine.Sleeping)
        {
            int power = _controls.PowerButton;
            state = power < 0
                ? "Standby"
                : $"Standby — hold {_bindings.Describe("button." + _controls.ButtonId(power))} to wake";
        }
        string audio = _audioError is null ? "" : $" · Audio unavailable: {_audioError}";
        string save = _options.SavePath is null ? " · Saving disabled" : "";
        string recording = _recorder is null ? "" : " · Recording replay";
        double fps = _emulation.FramesPerSecond;
        string speed = _paused ? "" : fps > 0
            ? $" · {fps:F1} FPS · {fps / 30:P0} speed" : " · Measuring speed";
        _status.Text = $"{state}{speed} · Frame {Machine.Frames:N0}{save}{audio}{recording}";
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _emulation.Dispose();
            _timer.Dispose();
            _audio?.Dispose();
            _saveLock?.Dispose();
        }
        base.Dispose(disposing);
    }
}
