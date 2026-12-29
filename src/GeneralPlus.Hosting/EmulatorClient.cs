// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Hosting;

/// <summary>
/// The interface's side of the emulator: the state it shows, and the commands
/// it sends to the host (<see cref="IEmulatorHost"/>).
/// </summary>
public sealed partial class EmulatorClient : IEmulatorEvents
{
    private const int InputCount = 10;
    private readonly IEmulatorHost _host;
    private DeviceProfileCatalog? _catalog;
    private readonly int[] _presses = new int[InputCount];
    // The game keys held down. One released by the game no longer counts when it comes up.
    private readonly HashSet<string> _heldKeys = [];
    private readonly int[] _keyPresses = new int[InputCount];

    /// <summary>Raised when state shown in the interface changes, possibly on another thread.</summary>
    public event Action? Changed;

    /// <summary>The open game's controls, resolved here as in the host; null before a game opens.</summary>
    public HandheldControls? Controls { get; private set; }

    /// <summary>The chosen sword, from 1, on boards with one.</summary>
    public int Sword { get; private set; } = 1;

    /// <summary>How deep the sword is to go, from 0 (out) to its profile's maximum.</summary>
    public int SwordDepth { get; private set; }

    /// <summary>Selected brake notch, from released to full.</summary>
    public int Brake { get; private set; }

    /// <summary>Selected power notch, from off to fast.</summary>
    public int Power { get; private set; }

    /// <summary>The selected profile ID, or auto for fingerprint detection.</summary>
    public string ProfileSelection { get; private set; } = "auto";

    /// <summary>The automatic result for this ROM, including the fallback when unmatched.</summary>
    public HandheldControls? AutomaticControls { get; private set; }

    /// <summary>Whether automatic selection found a matching ROM fingerprint.</summary>
    public bool AutomaticProfileMatched { get; private set; }

    /// <summary>The device's name for the interface; an unrecognized ROM says so.</summary>
    public string ProfileName => ProfileSelection == "auto" && !AutomaticProfileMatched
        ? "No matching profile" : Controls?.Name ?? "Device profile";

    /// <summary>The device's name and whether it was chosen automatically.</summary>
    public string ProfileSummary => ProfileSelection == "auto" ? $"Automatic · {ProfileName}" : ProfileName;

    /// <summary>The profiles the open game can switch to.</summary>
    public IReadOnlyList<HandheldControls> CompatibleProfiles { get; private set; } = [];

    /// <summary>Locally imported cards and the inserted image, for devices with a slot.</summary>
    public CardSlotState Cards { get; private set; } = new([], null, null);

    /// <summary>Whether physical movement readings are available and enabled.</summary>
    public DeviceMotionStatus DeviceMotion { get; private set; }

    /// <summary>
    /// Whether the player wants the host's sensors to move the device. Off until asked for:
    /// carrying or holding a phone would otherwise count as movement, and sensors cost battery.
    /// </summary>
    public bool UseDeviceMotion { get; set; }

    /// <summary>Whether the game has the device's barcode reader switched on, so that it reads a swiped card.</summary>
    public bool CardReaderOn { get; private set; }

    /// <summary>Whether emulation is paused.</summary>
    public bool Paused { get; private set; }

    /// <summary>Whether the sound is off.</summary>
    public bool Muted { get; private set; }

    /// <summary>The volume in percent until the player chooses one.</summary>
    public const int DefaultVolume = 50;

    /// <summary>The volume in percent; 100 is the device's own level.</summary>
    public int Volume { get; private set; } = DefaultVolume;

    /// <summary>Whether nothing is heard: muted, or turned all the way down.</summary>
    public bool Silent => Muted || Volume == 0;

    /// <summary>Whether the interface fills the screen.</summary>
    public bool Fullscreen { get; private set; }

    /// <summary>The last second's statistics from the host.</summary>
    public EmulatorStats Stats { get; private set; }

    /// <summary>The display's width over its height, as the host last reported it.</summary>
    public double ScreenAspect { get; private set; } = 1;

    /// <summary>Emulated speed relative to the hardware, which runs 30 frames per second.</summary>
    public double Speed => Stats.FramesPerSecond / 30;

    /// <summary>The fault that stopped emulation, if any.</summary>
    public string? Error { get; private set; }

    /// <summary>The host's last status line.</summary>
    public string? Status { get; private set; }

    /// <summary>A client sending commands to <paramref name="host"/>.</summary>
    public EmulatorClient(IEmulatorHost host)
    {
        _host = host;
    }

    /// <summary>
    /// Move or turn the device, choose or move a sword, choose an accessory, or swipe or slash a card.
    /// What the device does not have is ignored. A card resumes a paused game, which then reads it.
    /// </summary>
    public void Send(InputCommand command)
    {
        switch (command.Action)
        {
            case InputActions.MotionShake when Controls?.Motion is not null && !Paused:
            case InputActions.MotionSwing when Controls is { Swung: true } && !Paused:
            case InputActions.MotionThrow or InputActions.MotionJump when Controls is { HandMoved: true } && !Paused:
                _host.SendInput(command);
                break;
            case InputActions.NfcSlash when Controls?.NfcReader?.Card(command.Value) is not null:
            case InputActions.BarcodeSwipe when Controls?.BarcodeReader?.HasCard(command.Value) == true:
                SetPaused(false);
                _host.SendInput(command);
                break;
            case InputActions.Brake or InputActions.Power when Controls?.Kind == ControlKind.TrainLevers:
                SetLever(command);
                break;
            case InputActions.MotionTilt:
                SetTilt(command.Value);
                break;
            case InputActions.MotionPhone when Controls?.Motion is not null && DeviceMotion == DeviceMotionStatus.Enabled:
                _host.SendInput(command);
                break;
            case InputActions.MotionFlip:
                Flip(command.Value == 1);
                break;
            case InputActions.SwordSelect:
                SelectSword(command.Value);
                break;
            case InputActions.SwordDepth:
                MoveSword(command.Value);
                break;
            case InputActions.SelectorSelect:
                SelectAccessory(command.Value);
                break;
            case InputActions.SelectorDepth:
                MoveAccessory(command.Value);
                break;
        }
    }

    /// <summary>Import, insert or eject a card, then refresh the library shown in the UI.</summary>
    public async Task CardAsync(CardCommand command)
    {
        if (Controls?.CardSlot is null)
        {
            throw new EmulatorHostException("This device has no card slot.");
        }
        HandheldControls controls = Controls;
        CardSlotState result = await _host.CardAsync(command);
        if (ReferenceEquals(Controls, controls))
        {
            Cards = result;
        }
        Changed?.Invoke();
    }

    /// <summary>
    /// Turns physical movement on or off beside the always available manual control, asking for
    /// access where needed. <see cref="UseDeviceMotion"/> stays off when no sensor answers.
    /// </summary>
    public async Task SetDeviceMotionAsync(bool enabled)
    {
        if (Controls is { MovesWithPhone: true } controls)
        {
            DeviceMotion = await _host.SetDeviceMotionAsync(enabled ? UseFor(controls) : DeviceMotionUse.None, true);
            UseDeviceMotion = enabled && DeviceMotion == DeviceMotionStatus.Enabled;
            Changed?.Invoke();
        }
    }

    private async Task StartDeviceMotionAsync(HandheldControls controls)
    {
        DeviceMotion = await _host.SetDeviceMotionAsync(UseDeviceMotion ? UseFor(controls) : DeviceMotionUse.None);
    }

    private static DeviceMotionUse UseFor(HandheldControls controls)
    {
        return controls.Motion is not null ? DeviceMotionUse.Follow
            : controls.MotionContact is not null ? DeviceMotionUse.Shake : DeviceMotionUse.None;
    }

    /// <summary>
    /// Opens the game in the ROM file <paramref name="name"/>; its controls come from <paramref name="catalog"/>, as the host resolves them.
    /// False when the running game could not be saved: it stays open, <see cref="Status"/> says why,
    /// and <paramref name="discardUnsaved"/> opens the new one regardless.
    /// </summary>
    public async Task<bool> OpenAsync(string name, RomImage rom, DeviceProfileCatalog catalog, string profile = "auto", bool discardUnsaved = false)
    {
        bool hasBootRom = _host.HasBootRom && catalog.AcceptsBootRom(rom, profile);
        HandheldControls automatic = catalog.Identify(rom, out bool matched, hasBootRom);
        HandheldControls controls = profile.Equals("auto", StringComparison.OrdinalIgnoreCase)
            ? automatic : catalog.Resolve(rom, profile, hasBootRom);
        ReleaseInputs();
        if (await ReplaceGameAsync(() => _host.OpenGameAsync(name, rom, profile, discardUnsaved)) is not { } status)
        {
            Changed?.Invoke();
            return false;
        }
        await StartDeviceMotionAsync(controls);
        _catalog = catalog;
        ProfileSelection = profile.Equals("auto", StringComparison.OrdinalIgnoreCase) ? "auto" : controls.Id;
        AutomaticControls = automatic;
        AutomaticProfileMatched = matched;
        Controls = controls;
        HasPreviousSave = await _host.HasPreviousSaveAsync();
        CompatibleProfiles = [.. catalog.Profiles.Where(controls.CanSwitchTo)];
        ResetAccessories();
        Cards = Controls.CardSlot is null ? new([], null, null)
            : await _host.CardAsync(new CardCommand(CardOperation.List));
        Stats = default;
        Status = status;
        Changed?.Invoke();
        return true;
    }

    // The fault that stopped the running game goes with it, and stays when it does (no status). It is
    // taken away first: either game may stop on a new fault meanwhile, which is the one to keep.
    private async Task<T> ReplaceGameAsync<T>(Func<Task<T>> replace)
    {
        string? fault = Error;
        bool replaced = false;
        Error = null;
        try
        {
            T status = await replace();
            replaced = status is not null;
            return status;
        }
        finally
        {
            if (!replaced)
            {
                Error ??= fault;
            }
        }
    }

    /// <summary>Takes a ROM file's contents and makes its fingerprint, before opening it.</summary>
    public Task<RomImage> PrepareRomAsync(byte[] contents) => _host.PrepareRomAsync(contents);

    /// <summary>Whether choosing <paramref name="profile"/> would restart the device.</summary>
    public bool RestartsDevice(string profile)
    {
        HandheldControls? controls = profile == "auto" ? AutomaticControls
            : _catalog?.Profiles.FirstOrDefault(item => item.Id == profile);
        return controls?.Id != Controls?.Id;
    }

    /// <summary>Changes the open device; the host retains flash progress and restarts it.</summary>
    public async Task SelectProfileAsync(string profile)
    {
        if (_catalog is null || AutomaticControls is null)
        {
            throw new EmulatorHostException("Open a ROM before choosing a device profile.");
        }
        HandheldControls controls = profile == "auto" ? AutomaticControls
            : _catalog.Profiles.FirstOrDefault(item => item.Id == profile)
                ?? throw new EmulatorHostException("That device profile is unavailable.");
        if (profile == ProfileSelection)
        {
            return;
        }
        ReleaseInputs();
        bool restarted = controls.Id != Controls?.Id;
        string status = restarted ? await ReplaceGameAsync(() => _host.SelectProfileAsync(profile))
            : await _host.SelectProfileAsync(profile);
        if (restarted)
        {
            await StartDeviceMotionAsync(controls);
        }
        Controls = controls;
        if (restarted)
        {
            ResetAccessories();
        }
        ProfileSelection = profile;
        Cards = controls.CardSlot is null ? new([], null, null)
            : await _host.CardAsync(new CardCommand(CardOperation.List));
        if (restarted)
        {
            Stats = default;
        }
        Status = status;
        Changed?.Invoke();
    }

    /// <summary>Pauses or resumes emulation.</summary>
    public void SetPaused(bool paused)
    {
        Paused = paused;
        _host.SetPaused(paused);
        Changed?.Invoke();
    }

    /// <summary>Silences or restores the sound.</summary>
    public void SetMuted(bool muted)
    {
        Muted = muted;
        _host.SetMuted(muted);
        Changed?.Invoke();
    }

    /// <summary>Sets the volume in percent. Turning it up or down also ends a mute.</summary>
    public void SetVolume(int percent)
    {
        Volume = Math.Clamp(percent, 0, 100);
        // Loudness is heard on a curve: the square spreads the change evenly over the slider.
        float level = Volume / 100f;
        _host.SetVolume(level * level);
        if (Muted)
        {
            SetMuted(false);
            return;
        }
        Changed?.Invoke();
    }

    /// <summary>Mutes, or makes the sound heard again, also when it was turned all the way down.</summary>
    public void ToggleSound()
    {
        if (Volume == 0)
        {
            SetVolume(DefaultVolume);
            return;
        }
        SetMuted(!Muted);
    }

    /// <summary>Saves the open game now.</summary>
    public void Save() => _host.Save();

    /// <summary>
    /// Continue the open game from a save container, such as one exported
    /// here or written by another frontend. A container for another game is
    /// refused with an <see cref="EmulatorHostException"/>.
    /// </summary>
    public Task ImportSaveAsync(byte[] container) => ReplaceSaveAsync(() => _host.ImportSaveAsync(container));

    /// <summary>Whether an import replaced a save of the open game that can be restored.</summary>
    public bool HasPreviousSave { get; private set; }

    /// <summary>Go back to the save the last import replaced; doing it again returns to the imported one.</summary>
    public Task RestorePreviousSaveAsync() => ReplaceSaveAsync(_host.RestorePreviousSaveAsync);

    private async Task ReplaceSaveAsync(Func<Task<string>> replace)
    {
        ReleaseInputs();
        Status = await ReplaceGameAsync(replace);
        HasPreviousSave = await _host.HasPreviousSaveAsync();
        ResetAccessories();
        if (Controls?.CardSlot is not null)
        {
            Cards = await _host.CardAsync(new CardCommand(CardOperation.List));
        }
        Changed?.Invoke();
    }

    /// <summary>Save and hand over the save container, in the .sav format every frontend reads.</summary>
    public Task ExportSaveAsync() => _host.ExportSaveAsync();

    /// <summary>Restarts the open device without restoring its running checkpoint.</summary>
    public async Task ColdBootAsync()
    {
        if (Controls is null)
        {
            throw new EmulatorHostException("Open a ROM before restarting the device.");
        }
        ReleaseInputs();
        string status = await ReplaceGameAsync(_host.ColdBootAsync);
        ResetAccessories();
        Stats = default;
        Status = status;
        Changed?.Invoke();
    }

    /// <summary>
    /// Press or release an input (a HandheldControls index). The keyboard and
    /// the on-screen buttons count separately, so either can hold it down.
    /// </summary>
    public void SetInput(int input, bool down)
    {
        if (Controls is null || input < 0 || input >= InputCount
            || input == KeyboardMap.MotionHold && !Controls.HoldsMotion)
        {
            return;
        }
        Count(_presses, input, down);
    }

    private bool IsDown(int input) => _presses[input] + _keyPresses[input] != 0;

    private void Count(int[] presses, int input, bool down)
    {
        bool wasDown = IsDown(input);
        presses[input] = Math.Max(0, presses[input] + (down ? 1 : -1));
        bool isDown = IsDown(input);
        if (isDown != wasDown)
        {
            _host.SetInput(input, isDown);
            ShowSwordHold(input, isDown);
            ShowToggleRelease(input, isDown);
        }
    }

    // The hold moves the sword all the way in or out.
    private void ShowSwordHold(int input, bool down)
    {
        if (input == KeyboardMap.SwordHold && Controls?.Sword is { } sword)
        {
            SwordDepth = down ? sword.MaximumDepth : 0;
            Changed?.Invoke();
        }
    }

    // The device itself springs back the switch this button releases.
    private void ShowToggleRelease(int input, bool down)
    {
        if (down && SelectedAccessory != 0 && Controls is { } controls && controls.ReleasesToggle(input))
        {
            SelectedAccessory = 0;
            Changed?.Invoke();
        }
    }

    // A device starts with its accessories out, and with the first sword at hand.
    private void ResetAccessories()
    {
        Flipped = false;
        SelectedAccessory = 0;
        AccessoryDepth = 0;
        Brake = 0;
        Power = 0;
        SwordDepth = 0;
        Sword = 1;
        if (Controls?.Sword is not null)
        {
            _host.SendInput(new InputCommand(InputActions.SwordSelect, Sword));
        }
    }

    /// <summary>Touch one quadrant of the displayed screen, or release with zero.</summary>
    public void SetTouchRegion(int region)
    {
        if (Controls?.TouchScreen is not null && region is >= 0 and <= 4)
        {
            _host.SetTouchRegion(region);
        }
    }

    /// <summary>The rotating handle clicked round by whole detents, clockwise positive.</summary>
    public void TurnHandle(int detents)
    {
        if (Controls?.Rotary is not null && detents is >= -1000 and <= 1000)
        {
            _host.TurnHandle(detents);
        }
    }

    /// <summary>A key change by <c>KeyboardEvent.code</c>: Space pauses, M mutes, the rest drive the game.</summary>
    public void OnKey(string code, bool down, bool repeat)
    {
        if (code is "Space" or "KeyM")
        {
            if (down && !repeat)
            {
                if (code == "Space")
                {
                    SetPaused(!Paused);
                }
                else
                {
                    ToggleSound();
                }
            }
            return;
        }
        if (Controls is null || repeat || !(down ? _heldKeys.Add(code) : _heldKeys.Remove(code)))
        {
            return;
        }
        DriveUnlessHeld(_controllerCodes, code, down);
    }

    // Presses or releases what a key's code stands for.
    private void Drive(string code, bool down)
    {
        if (Controls is null)
        {
            return;
        }
        if (code == ControllerMap.NextAccessory)
        {
            if (down)
            {
                ChooseNextAccessory();
            }
            return;
        }
        if (KeyboardMap.LeverStep(code, Controls) is { } lever)
        {
            if (down)
            {
                int current = lever.Action == InputActions.Brake ? Brake : Power;
                SetLever(new InputCommand(lever.Action, current + lever.Step));
            }
            return;
        }
        if (KeyboardMap.SlideFor(code, Controls) is var slide && slide != 0)
        {
            HoldSlideKey(slide, down);
            return;
        }
        if (KeyboardMap.TiltFor(code, Controls) is var tilt && tilt != 0)
        {
            HoldTiltKey(tilt, down);
            return;
        }
        if (KeyboardMap.IsFlip(code, Controls))
        {
            if (down)
            {
                Flip(!Flipped);
            }
            return;
        }
        if (KeyboardMap.IsToggle(code, Controls))
        {
            if (down)
            {
                SelectAccessory(1 - SelectedAccessory);
            }
            return;
        }
        int input = KeyboardMap.InputFor(code, Controls);
        if (input >= 0)
        {
            Count(_keyPresses, input, down);
        }
        else if (down && KeyboardMap.CommandFor(code, Controls) is { } command)
        {
            Send(command);
        }
    }

    /// <summary>Where the interface shows the game screen, for hosts with their own surface.</summary>
    public void SetScreenBounds(ScreenBounds bounds)
    {
        _host.SetScreenBounds(bounds);
    }

    /// <summary>The interface entered or left fullscreen.</summary>
    public void OnFullscreenChanged(bool active)
    {
        Fullscreen = active;
        Changed?.Invoke();
    }

    void IEmulatorEvents.OnStatus(string text)
    {
        Status = text;
        Changed?.Invoke();
    }

    void IEmulatorEvents.OnCardReader(bool on)
    {
        CardReaderOn = on;
        Changed?.Invoke();
    }

    void IEmulatorEvents.OnTurnedOver(bool turnedOver)
    {
        TurnedOver = turnedOver;
        Changed?.Invoke();
    }

    void IEmulatorEvents.OnStopped(string reason)
    {
        Error = reason;
        Changed?.Invoke();
    }

    void IEmulatorEvents.OnStats(EmulatorStats stats)
    {
        Stats = stats;
        Changed?.Invoke();
    }

    void IEmulatorEvents.OnScreenSize(int width, int height)
    {
        ScreenAspect = (double)width / height;
        Changed?.Invoke();
    }

    /// <summary>Release every held input, as before another game opens; keys and buttons still down no longer count.</summary>
    private void ReleaseInputs()
    {
        ReleaseSlideKeys();
        ReleaseTilt();
        _heldKeys.Clear();
        _spentInputs.UnionWith(_controllerInputs);
        _controllerCodes.Clear();
        if (Controls?.TouchScreen is not null)
        {
            _host.SetTouchRegion(0);
        }
        for (int input = 0; input < InputCount; input++)
        {
            if (IsDown(input))
            {
                _presses[input] = 0;
                _keyPresses[input] = 0;
                _host.SetInput(input, false);
                ShowSwordHold(input, down: false);
            }
        }
    }
}
