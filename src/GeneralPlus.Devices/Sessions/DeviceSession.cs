// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

/// <summary>A newly opened session with the selected board configured and no host time applied.</summary>
public sealed class DeviceSession
{
    /// <summary>The machine and its persistent state.</summary>
    public PersistentSession Session { get; }

    /// <summary>The wiring selected from the original cartridge image.</summary>
    public HandheldControls Controls { get; }

    /// <summary>Whether the machine resumed the saved running state.</summary>
    public bool Resumed { get; }

    /// <summary>Identify a file-backed cartridge before opening its optional boot ROM and save.</summary>
    public static DeviceSession OpenFile(DeviceProfileCatalog catalog, string profile, string gamePath,
        string? bootPath, string? savePath, CheckpointPolicy policy = CheckpointPolicy.ResumeIfCompatible)
    {
        if (policy == CheckpointPolicy.RequireResume && !File.Exists(savePath))
        {
            throw new FileNotFoundException("Initial save does not exist.", savePath);
        }
        var cartridge = new CartridgeFile(gamePath);
        HandheldControls controls = catalog.Resolve(cartridge.Contents, profile);
        return new DeviceSession(controls, policy, () => PersistentSession.LoadFile(cartridge, bootPath, savePath));
    }

    /// <summary>Open a previously identified in-memory cartridge in independent boot mode.</summary>
    public static DeviceSession Open(byte[] game, HandheldControls controls, byte[]? save,
        CheckpointPolicy policy = CheckpointPolicy.ResumeIfCompatible)
    {
        return new DeviceSession(controls, policy, () => PersistentSession.LoadIndependent(game, save));
    }

    private DeviceSession(HandheldControls controls, CheckpointPolicy policy, Func<PersistentSession> load)
    {
        Controls = controls;
        Session = controls.Definition.Soc switch
        {
            SystemOnChip.Gpl951xx => load(),
            _ => throw new NotSupportedException($"Unsupported chip family '{controls.Definition.Soc}'.")
        };
        Resumed = policy != CheckpointPolicy.ColdBoot && Restore(policy);
        controls.ConfigureHardware(Session.Machine);
    }

    private bool Restore(CheckpointPolicy policy)
    {
        if (!Session.RestoreSession())
        {
            if (policy != CheckpointPolicy.ResumeIfCompatible && Session.LastRestoreError is string error)
            {
                throw new InvalidDataException($"Initial checkpoint cannot be restored: {error}");
            }
            if (policy == CheckpointPolicy.RequireResume)
            {
                throw new InvalidDataException("The save has no resumable session.");
            }
            return false;
        }
        if (Controls.Definition.MatchesCheckpointHardware(Session.Machine))
        {
            return true;
        }
        if (policy != CheckpointPolicy.ResumeIfCompatible)
        {
            throw new InvalidDataException("Initial checkpoint uses different device hardware.");
        }
        // A different board needs firmware initialization. Keep its saved flash and RTC.
        Session.Machine.Reset();
        return false;
    }
}
