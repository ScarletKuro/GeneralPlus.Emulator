// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Diagnostics;

/// <summary>Shared, read-only loading of a ROM and optional save; no offline clock advancement.</summary>
public sealed class DiagnosticSession
{
    private readonly string _rom;
    private readonly string? _boot;

    /// <summary>The loaded board, whatever its chip; its save files are never written.</summary>
    public DeviceSession Device { get; }

    /// <summary>The board wiring resolved for the ROM, already configured on the machine.</summary>
    public HandheldControls Controls { get; }

    /// <summary>Whether the save's running checkpoint was restored; otherwise the game boots.</summary>
    public bool Resumed { get; }

    /// <summary>A warning that the board is only assumed, as no profile lists the ROM; null when it is known or was chosen.</summary>
    public string? BoardWarning { get; }

    /// <summary>Loads a ROM with an optional save and resolves its board wiring.</summary>
    /// <param name="rom">The game image: SPI flash, NAND or ROM.</param>
    /// <param name="boot">The reference BIOS; null for independent mode.</param>
    /// <param name="save">A save container to resume from; null to boot.</param>
    /// <param name="profile">A profile id, or <c>auto</c> for the one that lists the ROM, or else the default board.</param>
    /// <param name="profilesDirectory">Profile directory; null for the profiles beside the tool.</param>
    /// <exception cref="FileNotFoundException">The save does not exist.</exception>
    /// <exception cref="InvalidDataException">The save's checkpoint cannot be restored, or belongs to different hardware.</exception>
    public DiagnosticSession(string rom, string? boot, string? save, string profile = "auto", string? profilesDirectory = null)
    {
        if (save is not null && !File.Exists(save))
        {
            throw new FileNotFoundException("Initial save does not exist.", save);
        }
        var catalog = DeviceProfileCatalog.LoadDirectory(profilesDirectory ?? Path.Combine(AppContext.BaseDirectory, "profiles"));
        _rom = rom;
        _boot = boot;
        var cartridge = new CartridgeFile(rom);
        var identity = RomIdentity.Of(cartridge.Image);
        if (profile.Equals("auto", StringComparison.OrdinalIgnoreCase) && catalog.Match(identity) is null)
        {
            Controls = DefaultBoards.For(catalog, identity, boot is not null);
            BoardWarning = $"Warning: no device profile lists this ROM. It runs on the default board, {Controls.Name}, whose buttons and other parts may differ. Choose one with --profile.";
        }
        else
        {
            Controls = catalog.Resolve(cartridge.Image, profile);
        }
        Device = DeviceSession.OpenFile(cartridge, Controls, boot, save, CheckpointPolicy.Strict);
        Resumed = Device.Resumed;
    }

    private DiagnosticSession(DiagnosticSession source, byte[] save, CheckpointPolicy policy)
    {
        _rom = source._rom;
        _boot = source._boot;
        Device = DeviceSession.Open(new CartridgeFile(_rom).Image, source.Controls, save, policy,
            _boot is null ? null : File.ReadAllBytes(_boot));
        Controls = Device.Controls;
        Resumed = Device.Resumed;
    }

    /// <summary>Remembers this moment: the machine, its storage and card, and what is held.</summary>
    /// <param name="inputs">The inputs driving the machine.</param>
    public SessionBookmark CreateBookmark(DeviceInputs inputs) => new(Device, inputs);

    /// <summary>
    /// Opens the game again where a bookmark was made. This session stays as it is, so a failure loses nothing.
    /// </summary>
    /// <param name="bookmark">A bookmark of this session, or of one it was reopened from.</param>
    /// <returns>The new session. Its inputs are released until <see cref="SessionBookmark.Resume"/>.</returns>
    /// <exception cref="InvalidDataException">The ROM file is no longer the one the bookmark was made with.</exception>
    public DiagnosticSession Reopen(SessionBookmark bookmark)
    {
        ArgumentNullException.ThrowIfNull(bookmark);
        var session = new DiagnosticSession(this, bookmark.Save, CheckpointPolicy.RequireResume);
        bookmark.InsertCard(session.Device.Machine);
        return session;
    }

    /// <summary>Opens the game again from another save. This session stays as it is, so a failure loses nothing.</summary>
    /// <param name="save">A save container of the same game; the file is only read.</param>
    /// <returns>The new session.</returns>
    /// <exception cref="InvalidDataException">The save cannot be restored, or belongs to another game or different hardware.</exception>
    public DiagnosticSession OpenSave(string save)
    {
        return new DiagnosticSession(this, File.ReadAllBytes(save), CheckpointPolicy.Strict);
    }
}
