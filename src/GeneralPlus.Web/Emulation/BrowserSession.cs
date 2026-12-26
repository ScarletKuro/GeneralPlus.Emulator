// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using System.Runtime.InteropServices.JavaScript;
using System.Security.Cryptography;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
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
    private const string SavePrefix = "save:";
    private const string PreviousPrefix = "previous:";
    private readonly string _key;

    private BrowserSession(string key, DeviceSession opened)
    {
        _key = key;
        Session = opened;
        Controls = opened.Controls;
        Resumed = opened.Resumed;
        Inputs = new DeviceInputs(Machine, Controls);
        if (Resumed && Session.OfflineSeconds(HostSeconds()) is { } away and > 0)
        {
            Session.AdvanceRtcSeconds(away);
            AdvancedSeconds = away;
        }
    }

    public DeviceSession Session { get; }

    public IMachine Machine => Session.Machine;

    public HandheldControls Controls { get; private set; }

    public DeviceInputs Inputs { get; private set; }

    /// <summary>Whether a running checkpoint was restored, rather than booting.</summary>
    public bool Resumed { get; }

    /// <summary>Seconds the game clock advanced for time away, when resumed.</summary>
    public ulong AdvancedSeconds { get; }

    /// <summary>Milliseconds the last save held up emulation, before IndexedDB took the container.</summary>
    public double LastSaveMilliseconds { get; private set; }

    /// <summary>Open a game with its save from IndexedDB.</summary>
    public static async Task<BrowserSession> OpenAsync(byte[] rom, RomFingerprint fingerprint, HandheldControls controls)
    {
        string key = fingerprint.Sha256;
        byte[]? save = await LoadStoredSaveAsync(SavePrefix + key);
        return new BrowserSession(key, DeviceSession.Open(rom, controls, save, fingerprint: fingerprint));
    }

    /// <summary>
    /// Open the running game with another save container, which replaces the stored save once the
    /// session has loaded it: a container for another game is refused. The running session is kept
    /// as the previous save.
    /// </summary>
    public static async Task<BrowserSession> ImportAsync(byte[] rom, RomFingerprint fingerprint, HandheldControls controls, byte[] container, BrowserSession replaced)
    {
        DeviceSession opened = DeviceSession.Open(rom, controls, container, fingerprint: fingerprint);
        await WorkerBridge.StoreImportedSave(SavePrefix + replaced._key, container, PreviousPrefix + replaced._key, replaced.Capture());
        return new BrowserSession(replaced._key, opened);
    }

    /// <summary>The save the last import replaced, or null when there is none.</summary>
    public Task<byte[]?> LoadPreviousSaveAsync()
    {
        return LoadStoredSaveAsync(PreviousPrefix + _key);
    }

    /// <summary>Restart with new wiring, retaining the current flash and RTC.</summary>
    public void SelectProfile(HandheldControls controls)
    {
        Session.ValidateProfile(controls);
        Inputs.Release();
        Machine.Reset();
        Controls = controls;
        Controls.ConfigureHardware(Machine);
        Inputs = new DeviceInputs(Machine, Controls);
    }

    /// <summary>
    /// Capture the running session and store it in IndexedDB; returns the
    /// container, the same format as every frontend's .sav files.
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

    /// <summary>The running session copied now, to encode over the next frames.</summary>
    public SaveCapture BeginCapture()
    {
        long started = Stopwatch.GetTimestamp();
        SaveCapture capture = Session.CaptureSave(HostSeconds());
        LastSaveMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        return capture;
    }

    /// <summary>Store a captured container in IndexedDB.</summary>
    public Task StoreAsync(byte[] container)
    {
        return WorkerBridge.StoreSave(SavePrefix + _key, container);
    }

    private static async Task<byte[]?> LoadStoredSaveAsync(string key)
    {
        using JSObject? stored = await WorkerBridge.LoadSave(key);
        return stored is null ? null : WorkerBridge.BytesOf(stored);
    }

    private static long HostSeconds()
    {
        return DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    }
}
