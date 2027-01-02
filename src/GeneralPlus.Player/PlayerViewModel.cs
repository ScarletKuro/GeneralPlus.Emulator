// SPDX-License-Identifier: GPL-2.0-or-later
using System.ComponentModel;
using System.Globalization;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

/// <summary>What the window shows and the commands it offers, on top of the shared emulator client.</summary>
internal sealed partial class PlayerViewModel : INotifyPropertyChanged
{
    private const string ReadyMessage = "Ready when you are. Open a ROM to begin.";
    private readonly PlayerHost _host;
    private readonly PlayerData? _data;
    private PlayerSettings _settings;
    private DeviceProfileCatalog? _catalog;
    private string? _message;
    private string? _romHash;
    private (string Name, RomImage Rom)? _openRom;
    // The ROM that did not open last, to try again with a profile the player imports for it.
    private (string Name, RomImage Rom)? _unopened;
    private int _openRequest;
    private bool _compiledCodeAvailable;
    private bool _toolbarVisible;
    private bool _restartOpen;

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>A view model for <paramref name="host"/>; without <paramref name="data"/> nothing is remembered.</summary>
    public PlayerViewModel(PlayerHost host, PlayerData? data)
    {
        _host = host;
        _data = data;
        _settings = data?.LoadSettings() ?? new PlayerSettings();
        Keys = KeyLayout.From(_settings.Keys);
        Client = new EmulatorClient(host) { DialogOpen = () => DialogOpen };
        Client.Changed += Refresh;
    }

    /// <summary>The emulator behind the window.</summary>
    public EmulatorClient Client { get; }

    /// <summary>Whether the emulator has started and can open a game.</summary>
    public bool Ready => _catalog is not null;

    /// <summary>Whether a game is open.</summary>
    public bool Playing => Client.Controls is not null;

    /// <summary>Whether no game is open.</summary>
    public bool Idle => !Playing;

    /// <summary>The line under the title: the device, or an invitation.</summary>
    public string Subtitle => Playing ? Client.ProfileName : "Your pocket arcade";

    /// <summary>The device and how it was chosen.</summary>
    public string ProfileSummary => Client.ProfileSummary;

    /// <summary>Whether an import replaced a save that can be restored.</summary>
    public bool HasPreviousSave => Client.HasPreviousSave;

    /// <summary>Whether the player paused the game.</summary>
    public bool Paused => Client.Paused;

    /// <summary>Whether the resume button is shown; a stopped game cannot resume.</summary>
    public bool ShowResume => Playing && !DialogOpen && Client is { Paused: true, Error: null };

    /// <summary>Whether the window fills the screen.</summary>
    public bool Fullscreen => Client.Fullscreen;

    /// <summary>Whether the toolbar shows: always in a window, on request in fullscreen.</summary>
    public bool ToolbarVisible => !Fullscreen || _toolbarVisible;

    /// <summary>Whether emulation stopped on a fault.</summary>
    public bool Failed => Client.Error is not null || (_host.ProfileProblem is { } problem && _message == problem);

    /// <summary>Whether the status bar shows: in fullscreen only to report a fault.</summary>
    public bool StatusVisible => !Fullscreen || Failed;

    /// <summary>What happened last.</summary>
    public string? StatusText => Client.Error is not { } error ? _message ?? Client.Status
        : _message is null ? $"Emulation stopped: {error}" : $"{_message} · Emulation stopped: {error}";

    /// <summary>The build's source revision.</summary>
    public string Build => $"Build {BuildInfo.ShortCommitSha}";

    /// <summary>What the open device's controls do.</summary>
    /// <summary>The keys the open device uses.</summary>
    public string KeyboardHints => Client.Controls is { } controls ? HintsFor(controls) : "";

    /// <summary>Whether this build can compile game code.</summary>
    public bool CompiledCodeAvailable => _compiledCodeAvailable;

    /// <summary>Whether games run as compiled code.</summary>
    public bool CompiledCode
    {
        get => _settings.CompiledCode;
        set
        {
            _host.SetCompiledCode(value);
            Remember(_settings with { CompiledCode = value });
        }
    }

    /// <summary>Whether speed figures are shown.</summary>
    public bool ShowPerformance
    {
        get => _settings.ShowPerformance;
        set => Remember(_settings with { ShowPerformance = value });
    }

    /// <summary>Whether the device's buttons are shown on screen.</summary>
    public bool ShowControls
    {
        get => _settings.ShowControls;
        set => Remember(_settings with { ShowControls = value });
    }

    /// <summary>Whether there are device buttons to show.</summary>
    public bool ControlsVisible => ShowControls && Playing;

    /// <summary>Whether there are speed figures to show.</summary>
    public bool PerformanceVisible => ShowPerformance && Playing;

    /// <summary>Frame rate, time per frame and speed.</summary>
    public string Performance => string.Create(CultureInfo.InvariantCulture,
        $"{Client.Stats.FramesPerSecond:F1} fps   {Client.Stats.AverageFrameTime:F1} ms   {Client.Speed * 100:F0}% speed");

    public bool RestartOpen => _restartOpen;

    /// <summary>Whether a dialog covers the game.</summary>
    public bool DialogOpen => _restartOpen || _profilesOpen || _keysOpen || _helpOpen || _cardsOpen || _linkOpen || UnsavedOpen;

    public async Task StartAsync()
    {
        try
        {
            HostStart start = await _host.StartAsync(new InterfaceEvents(Client), _settings.CompiledCode);
            _catalog = start.Profiles;
            _compiledCodeAvailable = start.CompiledCodeAvailable;
            Client.SetVolume(_settings.Volume);
            _message = _host.ProfileProblem ?? start.ProfileProblem ?? ReadyMessage;
            LoadBootRom();
        }
        catch (EmulatorHostException exception)
        {
            _message = exception.Message;
        }
        Refresh();
    }

    /// <summary>Show a message in the status bar.</summary>
    public void Report(string message)
    {
        _message = message;
        Refresh();
    }

    /// <summary>
    /// Open the game <paramref name="read"/> gives, or none if it gives null, resuming its save.
    /// A large ROM takes a while to read and hash: one asked for meanwhile is opened instead.
    /// </summary>
    public async Task OpenRomAsync(string name, Func<Task<byte[]?>> read)
    {
        int request = ++_openRequest;
        Report($"Opening {name}…");
        if (await read() is not { } contents || request != _openRequest)
        {
            return;
        }
        RomImage rom = await Client.PrepareRomAsync(contents);
        if (request == _openRequest)
        {
            await OpenRomAsync(name, rom);
        }
    }

    // With the profile the player has just chosen or imported for the ROM, if there is one.
    private async Task OpenRomAsync(string name, RomImage rom, bool discardUnsaved = false, string? chosen = null)
    {
        if (_catalog is null)
        {
            return;
        }
        _unopened = null;
        Report($"Opening {name}…");
        try
        {
            string hash = rom.Fingerprint.Sha256;
            RememberedProfile remembered = chosen is not null ? RememberedProfile.Choose(chosen, _catalog, rom)
                : RememberedProfile.Recall(_settings.Profiles.GetValueOrDefault(hash), _catalog, rom);
            if (remembered.Selection is not { } selection)
            {
                AskForDevice(name, rom);
                return;
            }
            bool opened = await Client.OpenAsync(name, rom, _catalog, selection, discardUnsaved);
            _message = null;
            if (!opened)
            {
                AskUnsaved("Open without saving", discard => OpenRomAsync(name, rom, discard, chosen));
                return;
            }
            _romHash = hash;
            _openRom = (name, rom);
            if (remembered.Replacement is { } replacement)
            {
                RememberProfile(hash, replacement);
            }
            _message ??= remembered.Notice;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException
            or ArgumentException or EmulatorHostException)
        {
            _message = $"{name} could not be opened: {exception.Message}";
            _unopened = CartridgeFile.IsSupportedSize(rom.Contents.Length) ? (name, rom) : null;
        }
        Refresh();
    }

    /// <summary>Replace the open game's progress with a save.</summary>
    public async Task ImportSaveAsync(string name, byte[] save)
    {
        try
        {
            await Client.ImportSaveAsync(save);
            _message = null;
        }
        catch (EmulatorHostException exception)
        {
            _message = $"{name} could not be imported: {exception.Message}";
        }
        Refresh();
    }

    /// <summary>Go back to the save the last import replaced.</summary>
    public async Task RestorePreviousSaveAsync()
    {
        try
        {
            await Client.RestorePreviousSaveAsync();
            _message = null;
        }
        catch (EmulatorHostException exception)
        {
            _message = $"The previous save could not be restored: {exception.Message}";
        }
        Refresh();
    }

    /// <summary>Write the open game's progress to a file the player chooses.</summary>
    public async Task ExportSaveAsync()
    {
        try
        {
            await Client.ExportSaveAsync();
        }
        catch (Exception exception) when (exception is EmulatorHostException or IOException or UnauthorizedAccessException)
        {
            Report($"The save could not be exported: {exception.Message}");
        }
    }

    public void Save()
    {
        _message = null;
        Client.Save();
    }

    public void TogglePaused()
    {
        if (Playing)
        {
            Client.SetPaused(!Client.Paused);
        }
    }

    /// <summary>Show or hide the toolbar in fullscreen.</summary>
    public void ToggleToolbar()
    {
        _toolbarVisible = !_toolbarVisible;
        Refresh();
    }

    public void HideToolbar()
    {
        if (_toolbarVisible)
        {
            ToggleToolbar();
        }
    }

    /// <summary>The window entered or left fullscreen.</summary>
    public void OnFullscreenChanged(bool fullscreen)
    {
        _toolbarVisible = false;
        Client.OnFullscreenChanged(fullscreen);
    }

    /// <summary>Ask whether to restart the device.</summary>
    public void ShowRestart()
    {
        if (Playing && !DialogOpen)
        {
            _restartOpen = true;
            HoldGame();
        }
    }

    public async Task RestartAsync()
    {
        if (!_restartOpen)
        {
            return;
        }
        try
        {
            await Client.ColdBootAsync();
            _message = null;
        }
        catch (EmulatorHostException exception)
        {
            _message = $"The device could not be restarted: {exception.Message}";
        }
        CloseDialog();
    }

    /// <summary>Close the open dialog without doing anything.</summary>
    public void CloseDialog()
    {
        if (!DialogOpen || _changingProfiles)
        {
            return;
        }
        _restartOpen = false;
        _profilesOpen = false;
        _unknownRom = null;
        _keysOpen = false;
        _helpOpen = false;
        _cardsOpen = false;
        _linkOpen = false;
        _endUnsavedGame = null;
        _choosingKeyFor = null;
        if (_pausedBefore is { } paused)
        {
            _pausedBefore = null;
            Client.SetPaused(paused);
        }
        else
        {
            Refresh();
        }
    }

    // Whether the game was paused before the open dialog held it; none while no dialog does.
    private bool? _pausedBefore;

    // Most dialogs hold the game and give back the state they found.
    private void HoldGame()
    {
        _pausedBefore = Client.Paused;
        Client.SetPaused(true);
    }

    private void Remember(PlayerSettings settings)
    {
        _settings = settings;
        try
        {
            _data?.StoreSettings(settings);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _message = $"Settings could not be saved: {exception.Message}";
        }
        Refresh();
    }

    // Everything shown derives from the client, which reports changes as a whole.
    private void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));

    private string HintsFor(HandheldControls controls)
    {
        var hints = new List<string>();
        if (controls.Kind == ControlKind.TrainLevers)
        {
            hints.Add($"{Keys.NamesFor("KeyW", "KeyS")} Brake");
            hints.Add($"{Keys.NamesFor("ArrowUp", "ArrowDown")} Power");
        }
        if (controls.HasDirections)
        {
            string keys = Keys.NamesFor(KeyboardMap.DirectionKeys(controls));
            hints.Add(controls.Kind switch
            {
                ControlKind.Lever => $"{keys} Lever",
                ControlKind.Straw => $"{keys} Straw",
                ControlKind.Rotary => $"{keys} Turn",
                _ when controls.Steered => $"{keys} Steer",
                ControlKind.Motion when controls.Leaned => $"{keys} Tilt",
                ControlKind.Motion => $"{keys} Move",
                ControlKind.Finger => $"{Keys.NameFor("KeyV")} + {keys} Rub",
                _ => $"{keys} Move"
            });
        }
        if (controls.WheelPulls)
        {
            hints.Add($"{Keys.NameFor("ArrowDown")} Pull");
        }
        if (controls.GearLever is not null)
        {
            hints.Add($"{Keys.NamesFor("ArrowUp", "ArrowDown")} Gear");
        }
        IEnumerable<string> buttons = Enumerable.Range(0, controls.ButtonCount)
            .Select(input => KeyboardMap.CodeFor(controls.ButtonId(input))).OfType<string>();
        hints.Add(string.Join(" ", buttons.Select(Keys.NameFor)) + " Buttons");
        if (controls.Microphone is not null)
        {
            hints.Add($"{Keys.NameFor("KeyB")} Microphone");
        }
        if (controls.MotionContact is not null)
        {
            hints.Add($"{Keys.NameFor("KeyR")} Shake");
        }
        if (controls.Swung)
        {
            hints.Add($"{Keys.NamesFor("KeyW", "KeyA", "KeyS", "KeyD")} Swing");
            hints.Add($"{Keys.NameFor("KeyR")} Spin");
        }
        else if (controls.Motion is not null)
        {
            hints.Add($"{Keys.NameFor("KeyB")} Shake");
        }
        if (controls.HandMoved)
        {
            hints.Add($"{Keys.NameFor("KeyN")} Throw");
            hints.Add($"{Keys.NameFor("KeyJ")} Jump");
        }
        if (controls.FootMat is not null)
        {
            hints.Add($"{Keys.NameFor("KeyJ")} Jump");
            hints.Add($"{Keys.NameFor("KeyH")} Home");
        }
        if (controls.Flip is not null)
        {
            hints.Add($"{Keys.NamesFor("KeyQ", "KeyE")} Tilt");
        }
        if (controls.TurnsOver)
        {
            hints.Add($"{Keys.NameFor("KeyF")} Turn over");
        }
        if (controls.Toggle is { } toggle)
        {
            hints.Add($"{Keys.NameFor("KeyF")} {toggle.Name}");
        }
        if (controls.Sword is { } sword)
        {
            hints.Add($"{Keys.NamesFor("ArrowLeft", "ArrowRight")} Move sword");
            hints.Add($"{Keys.NameFor("KeyV")} Thrust");
            hints.Add($"1–{sword.Identities.Length} Sword");
        }
        if (controls.Selector is { Encoder: not null } sticks)
        {
            hints.Add($"{Keys.NamesFor("ArrowDown", "ArrowUp")} Move {sticks.Name.ToLowerInvariant()}");
            hints.Add($"0–{sticks.Choices.Length - 1} {sticks.Name}");
        }
        hints.Add($"{Keys.NameFor("Space")} Pause");
        hints.Add("F11 Fullscreen");
        return string.Join("  ·  ", hints);
    }
}
