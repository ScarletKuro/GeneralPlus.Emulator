// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using GeneralPlus.Core.Chips.Gpl951xx;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Mobile.Emulation;

/// <summary>
/// One opened game with its save in the app's storage, one file per game
/// image: it resumes the saved session where it was and advances the clock
/// for the time away, as the browser host does.
/// </summary>
internal sealed class AndroidSession
{
    private readonly string _savePath;

    public PersistentSession Session { get; }

    public Gpl951xx Machine => Session.Machine;

    public HandheldControls Controls { get; private set; }

    public DeviceInputs Inputs { get; private set; }

    public byte[] Rom { get; }

    public bool Resumed { get; private set; }

    public ulong AdvancedSeconds { get; private set; }

    public double LastSaveMilliseconds { get; private set; }

    private AndroidSession(string savePath, PersistentSession session, HandheldControls controls, byte[] rom)
    {
        _savePath = savePath;
        Session = session;
        Controls = controls;
        Rom = rom;
        Restore();
    }

    /// <summary>Opens a game, continuing its stored save or <paramref name="importedSave"/>, which then replaces it.</summary>
    public static AndroidSession Open(string saveDirectory, byte[] rom, DeviceProfileCatalog catalog, string profile, byte[]? importedSave = null)
    {
        string path = Path.Combine(saveDirectory, Convert.ToHexString(SHA256.HashData(rom)) + ".sav");
        byte[]? save = importedSave ?? (File.Exists(path) ? File.ReadAllBytes(path) : null);
        PersistentSession session = PersistentSession.LoadIndependent(rom, save);
        if (importedSave is not null)
        {
            Store(path, importedSave);
        }
        return new AndroidSession(path, session, catalog.Resolve(rom, profile), rom);
    }

    /// <summary>Restart with new wiring, retaining the current flash and RTC.</summary>
    public void SelectProfile(HandheldControls controls)
    {
        Inputs.Release();
        Machine.Reset();
        Controls = controls;
        Controls.ConfigureHardware(Machine);
        Inputs = new DeviceInputs(Machine, Controls);
    }

    /// <summary>Saves the session and returns the save container.</summary>
    public byte[] Save()
    {
        long started = Stopwatch.GetTimestamp();
        byte[] container = Session.CreateSaveContainer(HostSeconds());
        Store(_savePath, container);
        LastSaveMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        return container;
    }

    /// <summary>The status line after opening, as the browser host words it.</summary>
    public string StartStatus()
    {
        if (!Resumed)
        {
            return "Started.";
        }
        return AdvancedSeconds > 0
            ? $"Resumed; the clock advanced {TimeSpan.FromSeconds(AdvancedSeconds):g} for time away."
            : "Resumed.";
    }

    [MemberNotNull(nameof(Inputs))]
    private void Restore()
    {
        if (Session.RestoreSession())
        {
            // A checkpoint captured with a different board cannot supply LCD
            // initialization that never ran; keep flash and RTC and boot again.
            Resumed = Controls.Definition.MatchesCheckpointHardware(Machine);
            if (!Resumed)
            {
                Machine.Reset();
            }
        }
        Controls.ConfigureHardware(Machine);
        Inputs = new DeviceInputs(Machine, Controls);
        if (Resumed && Session.OfflineSeconds(HostSeconds()) is { } away and > 0)
        {
            Machine.AdvanceRtcSeconds(away);
            AdvancedSeconds = away;
        }
    }

    // Written beside, then moved over the old file, so a crash leaves one or the other.
    private static void Store(string path, byte[] container)
    {
        string temporary = path + ".tmp";
        File.WriteAllBytes(temporary, container);
        File.Move(temporary, path, overwrite: true);
    }

    private static long HostSeconds()
    {
        return DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    }
}
