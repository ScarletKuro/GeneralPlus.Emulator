// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices.Profiles;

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
    /// </summary>
    Task<string?> OpenGameAsync(string name, RomImage rom, string profile, bool discardUnsaved = false);

    /// <summary>
    /// Takes a ROM file's contents and makes its fingerprint, which can take seconds, without holding
    /// up the interface where the host can.
    /// </summary>
    Task<RomImage> PrepareRomAsync(byte[] contents) => Task.Run(() => new RomImage(contents, RomFingerprint.Of(contents)));

    /// <summary>Selects a profile for the open ROM, restarting when the device changes.</summary>
    Task<string> SelectProfileAsync(string profile);

    /// <summary>
    /// Adds a device profile to those games can use, and keeps it. Nothing changes when the file is no
    /// valid profile or cannot be stored. The running game keeps the board it has.
    /// </summary>
    /// <param name="json">The profile's file.</param>
    /// <param name="game">The chip family of the game it is for, if known.</param>
    Task<ProfileImport> ImportProfileAsync(string json, ChipFamily? game);

    /// <summary>Forgets an imported device profile, and gives those that are left.</summary>
    Task<DeviceProfileCatalog> RemoveProfileAsync(string id);

    /// <summary>Hands a device profile's file to the player.</summary>
    Task ExportProfileAsync(string fileName, string json);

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

    /// <summary>Saves and hands the player the save container, also when it cannot be stored; the status then says so.</summary>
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

    /// <summary>The system's clipboard and sharing, for hosts whose page cannot reach them itself; otherwise null.</summary>
    ITextSharing? TextSharing => null;

    /// <summary>The ways this host can link a device with this link to another.</summary>
    LinkMethods LinkMethodsFor(LinkProfile link) => LinkMethods.None;

    /// <summary>
    /// Starts a link over the internet. The other player answers the invite code with
    /// <see cref="AnswerInviteAsync"/>, and <see cref="AcceptReplyAsync"/> opens the link with their reply.
    /// </summary>
    /// <returns>The invite code.</returns>
    /// <exception cref="EmulatorHostException">There is no way to connect, with a message for the player.</exception>
    Task<string> InviteAsync() => throw new EmulatorHostException(LinkStatus.Unavailable.Message);

    /// <summary>Joins a link over the internet by its invite code.</summary>
    /// <returns>The reply code for the player who invited.</returns>
    /// <exception cref="EmulatorHostException">The code is not usable, with a message for the player.</exception>
    Task<string> AnswerInviteAsync(string invite) => throw new EmulatorHostException(LinkStatus.Unavailable.Message);

    /// <summary>Opens the link of <see cref="InviteAsync"/> with the other player's reply code.</summary>
    /// <exception cref="EmulatorHostException">The code is not usable, with a message for the player.</exception>
    Task AcceptReplyAsync(string reply) => throw new EmulatorHostException(LinkStatus.Unavailable.Message);

    /// <summary>Host a link with a device nearby, join one, or end any link; progress arrives through <see cref="IEmulatorEvents.OnLinkStatus"/>.</summary>
    /// <param name="mode">What to do.</param>
    /// <returns>The link status once the request has started.</returns>
    /// <exception cref="EmulatorHostException">The link cannot be opened, for example without Bluetooth permission.</exception>
    Task<LinkStatus> LinkAsync(LinkMode mode)
    {
        return Task.FromResult(LinkStatus.Unavailable);
    }
}
