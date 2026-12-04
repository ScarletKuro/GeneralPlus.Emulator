// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using System.Security.Cryptography;
using GeneralPlus.Core.Hardware;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Web.Interop;

namespace GeneralPlus.Web.Emulation;

/// <summary>
/// A game session in the browser: the core's file-based session over the
/// in-memory file system, with its save container kept in IndexedDB.
/// </summary>
/// <remarks>
/// Saves are keyed by the SHA-256 of the ROM file, so the same game finds its
/// save whatever the file is called. Only independent boot is offered.
/// </remarks>
internal sealed class BrowserSession
{
    private const string GameDirectory = "/games";
    private const string SaveDirectory = "/saves";
    private readonly string _key;
    private readonly string _savePath;

    private BrowserSession(string key, string savePath, PersistentSession session, HandheldControls controls)
    {
        _key = key;
        _savePath = savePath;
        Session = session;
        Controls = controls;
    }

    public PersistentSession Session { get; }

    public Gpl951xx Machine => Session.Machine;

    public HandheldControls Controls { get; }

    /// <summary>Whether a running checkpoint was restored, rather than booting.</summary>
    public bool Resumed { get; private set; }

    /// <summary>Seconds the game clock advanced for time away, when resumed.</summary>
    public ulong AdvancedSeconds { get; private set; }

    /// <summary>
    /// Open a game with its save from IndexedDB or, when given, with an
    /// imported save container, which replaces the stored save once the
    /// session has loaded it: a container for another game is refused.
    /// </summary>
    public static async Task<BrowserSession> OpenAsync(byte[] rom, DeviceProfileCatalog catalog, byte[]? importedSave = null)
    {
        string key = "save:" + Convert.ToHexString(SHA256.HashData(rom));
        Directory.CreateDirectory(GameDirectory);
        Directory.CreateDirectory(SaveDirectory);
        string gamePath = Path.Combine(GameDirectory, key[5..] + ".bin");
        string savePath = Path.Combine(SaveDirectory, key[5..] + ".sav");
        await File.WriteAllBytesAsync(gamePath, rom);
        byte[]? save = importedSave;
        if (save is null && await WorkerBridge.LoadSave(key) is { } stored)
        {
            save = Convert.FromBase64String(stored);
        }
        if (save is null)
        {
            File.Delete(savePath);
        }
        else
        {
            await File.WriteAllBytesAsync(savePath, save);
        }

        PersistentSession session;
        try
        {
            session = PersistentSession.LoadIndependent(gamePath, savePath);
        }
        finally
        {
            // The session keeps the image in memory; the file copy would only
            // hold another ROM's worth of browser memory.
            File.Delete(gamePath);
        }
        if (importedSave is not null)
        {
            await WorkerBridge.StoreSave(key, importedSave);
        }
        HandheldControls controls = catalog.Resolve(rom, "auto");
        var browser = new BrowserSession(key, savePath, session, controls);
        browser.Restore();
        return browser;
    }

    /// <summary>
    /// Write the running session to the in-memory file, then to IndexedDB.
    /// Returns the milliseconds it blocked emulation before handing the
    /// container to IndexedDB.
    /// </summary>
    public async Task<double> SaveAsync()
    {
        long started = Stopwatch.GetTimestamp();
        Session.SaveSession(HostSeconds());
        byte[] container = File.ReadAllBytes(_savePath);
        double blocked = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        await WorkerBridge.StoreSave(_key, container);
        return blocked;
    }

    /// <summary>The save container last written by <see cref="SaveAsync"/>, the same format as the desktop's .sav files.</summary>
    public byte[] ReadContainer()
    {
        return File.ReadAllBytes(_savePath);
    }

    /// <summary>Remove the in-memory save file once the session ends; IndexedDB keeps the save.</summary>
    public void Close()
    {
        File.Delete(_savePath);
    }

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
