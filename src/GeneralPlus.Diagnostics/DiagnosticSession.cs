// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Diagnostics;

/// <summary>Shared, read-only loading of a ROM and optional save; no offline clock advancement.</summary>
public sealed class DiagnosticSession
{
    /// <summary>The loaded session; its save files are never written.</summary>
    public PersistentSession Session { get; }

    /// <summary>The board wiring resolved for the ROM, already configured on the machine.</summary>
    public HandheldControls Controls { get; }

    /// <summary>Whether the save's running checkpoint was restored; otherwise the game boots.</summary>
    public bool Resumed { get; }

    /// <summary>Loads a ROM with an optional save and resolves its board wiring.</summary>
    /// <param name="rom">The SPI flash game image.</param>
    /// <param name="boot">The reference BIOS; null for independent mode.</param>
    /// <param name="save">A save container to resume from; null to boot.</param>
    /// <param name="profile">A profile id, or <c>auto</c> to detect it from the ROM.</param>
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
        Controls = catalog.Resolve(File.ReadAllBytes(rom), profile);
        Session = boot is null ? PersistentSession.LoadIndependent(rom, save) : PersistentSession.Load(boot, rom, save);
        Resumed = Session.RestoreSession();
        if (Session.LastRestoreError is not null)
        {
            throw new InvalidDataException("Initial checkpoint cannot be restored: " + Session.LastRestoreError);
        }
        if (Resumed && !Controls.Definition.MatchesCheckpointHardware(Session.Machine))
        {
            throw new InvalidDataException("Initial checkpoint uses different device hardware.");
        }
        Controls.ConfigureHardware(Session.Machine);
    }
}
