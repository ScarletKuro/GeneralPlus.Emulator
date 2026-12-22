// SPDX-License-Identifier: GPL-2.0-or-later
using System.Security.Cryptography;
using System.Text;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using BootMode = GeneralPlus.Core.Chips.Gpl951.BootMode;
using GeneralPlus.Core.Chips.Gpl951;

namespace GeneralPlus.Desktop;

internal sealed partial class EmulatorWindow
{
    private readonly Dictionary<string, string?> _selectionSaves = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Control> _sessionControls = [];
    private readonly string? _menuSaveDirectory;
    private readonly ToolStripMenuItem _bootMenu = new("Boot mode");
    private readonly ToolStripMenuItem _referenceModeItem = new("Reference BIOS");
    private readonly ToolStripMenuItem _independentModeItem = new("Independent (no BIOS)");
    private readonly ToolStripMenuItem _biosFileItem = new();
    private readonly ToolStripMenuItem _recordMenu = new("Record replay…");
    private readonly ToolStripMenuItem _menuSave = new("Save game");
    private readonly Button? _saveButton;
    private bool _menuActive;

    private void InitializeMenu()
    {
        var menu = new MenuStrip();
        var file = new ToolStripMenuItem("File");
        var open = new ToolStripMenuItem("Open ROM…")
        {
            ShortcutKeys = _bindings.FirstKey("app.openRom")
        };
        open.Click += (_, _) => OpenRom();
        _menuSave.Click += (_, _) => SaveFromControl();
        var exit = new ToolStripMenuItem("Exit");
        exit.Click += (_, _) => Close();
        _recordMenu.Click += (_, _) => ChooseRecording();
        var stopRecord = new ToolStripMenuItem("Stop recording");
        stopRecord.Click += (_, _) => StopRecording();
        file.DropDownItems.AddRange([open, new ToolStripSeparator(), _menuSave, _recordMenu, stopRecord, exit]);

        _referenceModeItem.Click += (_, _) => SelectBootMode(BootMode.ReferenceRom);
        _independentModeItem.Click += (_, _) => SelectBootMode(BootMode.Independent);
        var chooseBios = new ToolStripMenuItem("Choose BIOS file…");
        chooseBios.Click += (_, _) => WithPausedSelection(() =>
        {
            string? path = PickBiosFile();
            if (path is not null)
            {
                ApplySelection(CreateSelection(_options.GamePath, BootMode.ReferenceRom, path));
            }
        });
        _biosFileItem.Enabled = false;
        _bootMenu.DropDownItems.AddRange([
            _referenceModeItem,
            _independentModeItem,
            new ToolStripSeparator(),
            chooseBios,
            _biosFileItem
        ]);
        menu.Items.AddRange([file, _bootMenu]);
        InitializeCardMenu(menu);
        InitializeControlsMenu(menu);
        menu.MenuActivate += (_, _) =>
        {
            _menuActive = true;
            _keysDown.Clear();
            ReleaseInputs();
        };
        menu.MenuDeactivate += (_, _) => _menuActive = false;
        MainMenuStrip = menu;
        Controls.Add(menu);
        _selectionSaves[SelectionKey(_options)] = _options.SavePath;
        UpdateSessionControls();
    }

    private void OpenRom()
    {
        WithPausedSelection(() =>
        {
            using var dialog = new OpenFileDialog
            {
                Title = "Open game ROM",
                Filter = "ROM images (*.bin;*.rom;*.img)|*.bin;*.rom;*.img|All files (*.*)|*.*",
                CheckFileExists = true,
                InitialDirectory = ExistingDirectory(_options.GamePath)
            };
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }
            string bootPath = _options.BootPath;
            if (LoaderFor(dialog.FileName, "auto", _options.BootMode) == BootMode.ReferenceRom && !File.Exists(bootPath))
            {
                string? selectedBios = PickBiosFile();
                if (selectedBios is null)
                {
                    return;
                }
                bootPath = selectedBios;
            }
            ApplySelection(CreateSelection(dialog.FileName, _options.BootMode, bootPath));
        });
    }

    private void SelectBootMode(BootMode mode)
    {
        WithPausedSelection(() =>
        {
            string bootPath = _options.BootPath;
            if (mode == BootMode.ReferenceRom && File.Exists(_options.GamePath) && !File.Exists(bootPath))
            {
                string? selectedBios = PickBiosFile();
                if (selectedBios is null)
                {
                    return;
                }
                bootPath = selectedBios;
            }
            ApplySelection(CreateSelection(_options.GamePath, mode, bootPath));
        });
    }

    private string? PickBiosFile()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Choose reference BIOS",
            Filter = "BIOS images (*.bin;*.rom)|*.bin;*.rom|All files (*.*)|*.*",
            FileName = Path.GetFileName(_options.BootPath),
            InitialDirectory = ExistingDirectory(_options.BootPath),
            CheckFileExists = true
        };
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
    }

    private void ApplySelection(DesktopOptions selection)
    {
        if (!File.Exists(selection.GamePath) && _session is null)
        {
            _options = selection;
            UpdateSessionControls();
            UpdateStatus();
            return;
        }
        if (_started && SelectionKey(selection) == SelectionKey(_options))
        {
            return;
        }

        DesktopSaveLock? nextLock = new(selection.SavePath);
        try
        {
            DeviceSession opened = LoadSelection(selection);
            if (opened.Resumed && opened.HasClock && !ChooseOfflineTime(opened, selection))
            {
                return;
            }
            if (selection.SavePath is not null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(selection.SavePath))!);
            }
            if (_started)
            {
                SaveSession();
            }

            DesktopSaveLock? previousLock = _saveLock;
            _saveLock = nextLock;
            nextLock = null;
            _options = selection;
            _framesRun = 0;
            _playback = null;
            ExitCode = 0;
            _selectionSaves[SelectionKey(selection)] = selection.SavePath;
            previousLock?.Dispose();
            AttachSession(opened);
            EnsureAudio();
            ShowRestoreWarning(opened);
            BeginSession();
        }
        finally
        {
            nextLock?.Dispose();
        }
    }

    private void WithPausedSelection(Action action)
    {
        StopRecording();
        bool paused = _paused;
        _timer.Stop();
        SetPaused(true);
        try
        {
            action();
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, exception.Message, "Cannot open selection", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            SetPaused(paused);
            if (_started)
            {
                _timer.Start();
            }
        }
    }

    private DesktopOptions CreateSelection(string gamePath, BootMode mode, string bootPath)
    {
        DesktopOptions selection = _options.WithSelection(gamePath, mode, bootPath, null);
        string key = SelectionKey(selection);
        if (!_selectionSaves.TryGetValue(key, out string? savePath) && _menuSaveDirectory is not null)
        {
            string name = Path.GetFileNameWithoutExtension(gamePath);
            if (name.Length > 60)
            {
                name = name[..60];
            }
            string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..12].ToLowerInvariant();
            string bios = LoaderFor(gamePath, selection.Controls, mode) == BootMode.Independent ? "independent" : "rom";
            savePath = Path.Combine(_menuSaveDirectory, $"{name}.{bios}.{hash}.sav");
        }
        DesktopOptions result = _options.WithSelection(gamePath, mode, bootPath, savePath);
        if (string.IsNullOrWhiteSpace(_options.GamePath)
            || !string.Equals(Path.GetFullPath(gamePath), Path.GetFullPath(_options.GamePath), StringComparison.OrdinalIgnoreCase))
        {
            result = result.WithControls("auto");
        }
        return result;
    }

    private void UpdateSessionControls()
    {
        UpdateCardMenuAvailability();
        foreach (Control control in _sessionControls)
        {
            control.Enabled = _started;
        }
        _recordMenu.Enabled = _session is not null;
        CartridgeFormat cartridge = _session?.Controls.Cartridge ?? CartridgeFormat.Spi;
        _bootMenu.Enabled = cartridge == CartridgeFormat.Spi;
        _menuSave.Enabled = _started && _options.SavePath is not null;
        _saveButton?.Enabled = _menuSave.Enabled;
        _referenceModeItem.Checked = _options.BootMode == BootMode.ReferenceRom;
        _independentModeItem.Checked = _options.BootMode == BootMode.Independent;
        _biosFileItem.Text = $"BIOS: {Path.GetFileName(_options.BootPath)}";
        _biosFileItem.ToolTipText = string.IsNullOrWhiteSpace(_options.BootPath)
            ? "No boot image selected." : Path.GetFullPath(_options.BootPath);
        string game = _started ? Path.GetFileName(_options.GamePath) : "No ROM loaded";
        string mode = cartridge switch
        {
            CartridgeFormat.Nand => "NAND",
            CartridgeFormat.Rom => "ROM",
            _ => _options.BootMode == BootMode.Independent ? "Independent BIOS" : "Reference BIOS"
        };
        Text = $"GeneralPlus · {game} · {mode}";
        UpdateSwordControls();
    }

    private DeviceSession LoadSelection(DesktopOptions selection)
    {
        string? boot = LoaderFor(selection.GamePath, selection.Controls, selection.BootMode) == BootMode.Independent ? null : selection.BootPath;
        return DeviceSession.OpenFile(_profiles, selection.Controls, selection.GamePath, boot, selection.SavePath,
            selection.ColdBoot ? CheckpointPolicy.ColdBoot : CheckpointPolicy.ResumeIfCompatible);
    }

    /// <summary>
    /// How a game boots under the chosen mode. NAND and ROM cartridges never use
    /// the BIOS; the chosen mode stays for the next SPI game.
    /// </summary>
    private BootMode LoaderFor(string gamePath, string controls, BootMode chosen)
    {
        return File.Exists(gamePath) && !_profiles.AcceptsBootRom(gamePath, controls)
            ? BootMode.Independent : chosen;
    }

    private string SelectionKey(DesktopOptions selection)
    {
        BootMode mode = LoaderFor(selection.GamePath, selection.Controls, selection.BootMode);
        string boot = mode == BootMode.ReferenceRom && !string.IsNullOrWhiteSpace(selection.BootPath)
            ? Path.GetFullPath(selection.BootPath) : "";
        string game = string.IsNullOrWhiteSpace(selection.GamePath) ? "" : Path.GetFullPath(selection.GamePath);
        return $"{game}\n{mode}\n{boot}".ToUpperInvariant();
    }

    private static string ExistingDirectory(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return Environment.CurrentDirectory;
        }
        string? directory = Path.GetDirectoryName(Path.GetFullPath(path));
        return Directory.Exists(directory) ? directory : Environment.CurrentDirectory;
    }
}
