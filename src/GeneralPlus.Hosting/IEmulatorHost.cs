// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Hosting;

/// <summary>
/// Runs the emulator for the interface: the browser's emulation worker, or the
/// emulator in an app's own process. The interface sends commands; the host
/// reports back through <see cref="IEmulatorEvents"/>.
/// </summary>
/// <remarks>
/// The game screen is the interface's <c>&lt;canvas id="screen"&gt;</c>
/// element (<see cref="ScreenElementId"/>): a host draws into it or puts its
/// own surface where it is. Failures a player should see are thrown as
/// <see cref="EmulatorHostException"/>.
/// </remarks>
public interface IEmulatorHost
{
    /// <summary>The id of the interface's game screen element.</summary>
    const string ScreenElementId = "screen";

    /// <summary>
    /// Whether the interface always fills the screen, as a browser page does in
    /// fullscreen: true for apps, whose window is the screen.
    /// </summary>
    bool FillsScreen => false;

    /// <summary>
    /// Whether the file picker can filter game images and saves by extension.
    /// Android's picker filters by MIME type, which .bin, .rom and .sav files
    /// have none of, so a filter there would gray them out.
    /// </summary>
    bool FiltersFilesByExtension => true;

    /// <summary>Whether the interface asks <see cref="PickFileAsync"/> for ROMs instead of using a file input of its own.</summary>
    bool PicksFiles => false;

    /// <summary>Lets the player pick a file; null when they pick none.</summary>
    /// <exception cref="EmulatorHostException">The file cannot be read.</exception>
    Task<HostFile?> PickFileAsync() => Task.FromResult<HostFile?>(null);

    /// <summary>Whether games that can start from a reference BIOS will: the player gave the host one.</summary>
    bool HasBootRom => false;

    /// <summary>Starts the emulator, reporting to <paramref name="events"/>.</summary>
    /// <param name="events">Where the host reports status, faults and statistics.</param>
    /// <param name="compiledCode">Whether to run game code compiled where the host can.</param>
    Task<HostStart> StartAsync(IEmulatorEvents events, bool compiledCode);

    /// <summary>
    /// Opens a game image, continuing its saved session; returns the status line. The running game is
    /// saved first. When that fails it stays open, the status says why, and the result is null,
    /// unless <paramref name="discardUnsaved"/> gives up its progress since the last save.
    /// Hosts that keep saves as files name them after the ROM file, <paramref name="name"/>.
    /// Its <paramref name="fingerprint"/> comes from <see cref="FingerprintAsync"/>.
    /// </summary>
    Task<string?> OpenGameAsync(string name, byte[] rom, RomFingerprint fingerprint, string profile, bool discardUnsaved = false);

    /// <summary>Hashes a ROM file, which can take seconds, without holding up the interface where the host can.</summary>
    Task<RomFingerprint> FingerprintAsync(byte[] rom) => Task.Run(() => RomFingerprint.Of(rom));

    /// <summary>Selects a profile for the open ROM, restarting when the device changes.</summary>
    Task<string> SelectProfileAsync(string profile);

    /// <summary>
    /// Continues the open game from a save container; returns the status line. The game as it was
    /// is kept as its previous save, one per game.
    /// </summary>
    Task<string> ImportSaveAsync(byte[] container);

    /// <summary>Whether the open game has a previous save, which an import replaced.</summary>
    Task<bool> HasPreviousSaveAsync();

    /// <summary>
    /// Continues the open game from its previous save, which the game as it was takes the place of;
    /// returns the status line.
    /// </summary>
    Task<string> RestorePreviousSaveAsync();

    /// <summary>Restarts the firmware in place, retaining flash progress and the inserted card.</summary>
    Task<string> ColdBootAsync();

    /// <summary>Saves and hands the player the save container.</summary>
    Task ExportSaveAsync();

    /// <summary>Manage the current device's removable card and local card library.</summary>
    Task<Devices.CardSlotState> CardAsync(Devices.CardCommand command);

    /// <summary>Presses or releases an input (a <c>HandheldControls</c> slot, 0 to 7).</summary>
    void SetInput(int input, bool down);

    /// <summary>Set the single screen contact: zero releases; 1–4 select the upper-left, upper-right, lower-left and lower-right quadrants.</summary>
    void SetTouchRegion(int region);

    /// <summary>Select a persistent accessory or switch position from the device profile.</summary>
    void SelectAccessory(int index);

    /// <summary>Apply a one-off action, such as a gesture or a sword's depth; an action the board cannot take is ignored.</summary>
    void SendInput(Devices.InputCommand command);

    /// <summary>Starts or stops moving the open device with the host's own motion sensors.</summary>
    /// <param name="use">What the open device can feel, or none to stop.</param>
    /// <param name="requestPermission">Whether to ask for access to the sensors, which browsers allow only from a tap.</param>
    Task<DeviceMotionStatus> SetDeviceMotionAsync(DeviceMotionUse use, bool requestPermission = false)
    {
        return Task.FromResult(DeviceMotionStatus.Unavailable);
    }

    /// <summary>Clicks the rotating handle round by whole detents, clockwise positive.</summary>
    void TurnHandle(int detents);

    /// <summary>Pauses or resumes emulation.</summary>
    void SetPaused(bool paused);

    /// <summary>Silences or restores the sound.</summary>
    void SetMuted(bool muted);

    /// <summary>Sets the amplitude sound plays at, from 0 for silence to 1 for the device's own level.</summary>
    void SetVolume(float gain);

    /// <summary>Saves the open game now.</summary>
    void Save();

    /// <summary>Turns compiled game code on or off, also while a game runs.</summary>
    void SetCompiledCode(bool enabled);

    /// <summary>
    /// The game screen element moved or changed size. Hosts that draw into the
    /// element itself ignore it; hosts with their own surface put it there.
    /// </summary>
    void SetScreenBounds(ScreenBounds bounds)
    {
    }

    /// <summary>Whether this host can link the running device with another, for profiles that have a link.</summary>
    bool CanLink => false;

    /// <summary>Host a link, join one or disconnect; progress arrives through <see cref="IEmulatorEvents.OnLinkStatus"/>.</summary>
    /// <param name="mode">What to do.</param>
    /// <returns>The link status once the request has started.</returns>
    /// <exception cref="EmulatorHostException">The link cannot be opened, for example without Bluetooth permission.</exception>
    Task<LinkStatus> LinkAsync(LinkMode mode)
    {
        return Task.FromResult(LinkStatus.Unavailable);
    }
}
