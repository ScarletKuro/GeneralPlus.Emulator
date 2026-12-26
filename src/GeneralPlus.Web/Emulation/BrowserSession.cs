// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices.JavaScript;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Hosting;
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
internal sealed class BrowserSession : RunningSession
{
    private const string SavePrefix = "save:";
    private const string PreviousPrefix = "previous:";
    private readonly string _key;

    private BrowserSession(string key, DeviceSession opened)
        : base(opened)
    {
        _key = key;
    }

    /// <summary>Open a game with its save from IndexedDB.</summary>
    public static async Task<BrowserSession> OpenAsync(RomImage rom, HandheldControls controls)
    {
        string key = rom.Fingerprint.Sha256;
        byte[]? save = await LoadStoredSaveAsync(SavePrefix + key);
        return new BrowserSession(key, DeviceSession.Open(rom, controls, save));
    }

    /// <summary>
    /// Open the running game with another save container, which replaces the stored save once the
    /// session has loaded it: a container for another game is refused. The running session is kept
    /// as the previous save.
    /// </summary>
    public static async Task<BrowserSession> ImportAsync(RomImage rom, HandheldControls controls, byte[] container, BrowserSession replaced)
    {
        // Ready to run before anything stored is replaced.
        var session = new BrowserSession(replaced._key, DeviceSession.Open(rom, controls, container));
        await WorkerBridge.StoreImportedSave(SavePrefix + replaced._key, container, PreviousPrefix + replaced._key, replaced.Capture());
        return session;
    }

    /// <summary>The save the last import replaced, or null when there is none.</summary>
    public Task<byte[]?> LoadPreviousSaveAsync()
    {
        return LoadStoredSaveAsync(PreviousPrefix + _key);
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
}
