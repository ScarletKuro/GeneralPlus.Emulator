// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Diagnostics;

/// <summary>Shared, read-only loading of a ROM and optional save; no offline clock advancement.</summary>
public sealed class DiagnosticSession
{
    public PersistentSession Session { get; }
    public HandheldControls Controls { get; }
    public bool Resumed { get; }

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
