// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices.JavaScript;
using System.Security.Cryptography;
using GeneralPlus.Core.Chips.Gpl951xx;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Web.Interop;

namespace GeneralPlus.Web.Emulation;

/// <summary>
/// A game session in the browser: the core's session over the ROM and save
/// bytes, with its save container kept in IndexedDB.
/// </summary>
/// <remarks>
/// Saves are keyed by the SHA-256 of the ROM file, so the same game finds its
/// save whatever the file is called. Only independent boot is offered.
/// </remarks>
internal sealed class BrowserSession
{
    private readonly string _key;

    private BrowserSession(string key, PersistentSession session, HandheldControls controls)
    {
        _key = key;
        Session = session;
        Controls = controls;
        Restore();
    }

    public PersistentSession Session { get; }

    public Gpl951xx Machine => Session.Machine;

    public HandheldControls Controls { get; private set; }

    public DeviceInputs Inputs { get; private set; }

    /// <summary>Whether a running checkpoint was restored, rather than booting.</summary>
    public bool Resumed { get; private set; }

    /// <summary>Seconds the game clock advanced for time away, when resumed.</summary>
    public ulong AdvancedSeconds { get; private set; }

    /// <summary>Milliseconds the last save held up emulation, before IndexedDB took the container.</summary>
    public double LastSaveMilliseconds { get; private set; }

    /// <summary>
    /// Open a game with its save from IndexedDB or, when given, with an
    /// imported save container, which replaces the stored save once the
    /// session has loaded it: a container for another game is refused.
    /// </summary>
    public static async Task<BrowserSession> OpenAsync(byte[] rom, DeviceProfileCatalog catalog, string profile, byte[]? importedSave = null)
    {
        string key = "save:" + Convert.ToHexString(SHA256.HashData(rom));
        byte[]? save = importedSave ?? await LoadStoredSaveAsync(key);
        PersistentSession session = PersistentSession.LoadIndependent(rom, save);
        if (importedSave is not null)
        {
            await WorkerBridge.StoreSave(key, importedSave);
        }
        HandheldControls controls = catalog.Resolve(rom, profile);
        return new BrowserSession(key, session, controls);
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

    /// <summary>
    /// Capture the running session and store it in IndexedDB; returns the
    /// container, the same format as the desktop's .sav files.
    /// </summary>
    public async Task<byte[]> SaveAsync()
    {
        byte[] container = Capture();
        await StoreAsync(container);
        return container;
    }

    /// <summary>The running session as a save container, taken now.</summary>
    public byte[] Capture()
    {
        long started = Stopwatch.GetTimestamp();
        byte[] container = Session.CreateSaveContainer(HostSeconds());
        LastSaveMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        return container;
    }

    /// <summary>Store a captured container in IndexedDB.</summary>
    public Task StoreAsync(byte[] container)
    {
        return WorkerBridge.StoreSave(_key, container);
    }

    private static async Task<byte[]?> LoadStoredSaveAsync(string key)
    {
        using JSObject? stored = await WorkerBridge.LoadSave(key);
        return stored is null ? null : WorkerBridge.BytesOf(stored);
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

    private static long HostSeconds()
    {
        return DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    }
}
