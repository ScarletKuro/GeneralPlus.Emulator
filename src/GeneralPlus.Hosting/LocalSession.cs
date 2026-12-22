// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using System.Security.Cryptography;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Hosting;

/// <summary>
/// One opened game with its save in the app's storage, one file per game
/// image: it resumes the saved session where it was and advances the clock
/// for the time away, as the browser host does.
/// </summary>
public sealed class LocalSession
{
    private readonly string _savePath;

    /// <summary>The opened device with its storage.</summary>
    public DeviceSession Session { get; }

    /// <summary>The running machine.</summary>
    public IMachine Machine => Session.Machine;

    /// <summary>The board's controls.</summary>
    public HandheldControls Controls { get; private set; }

    /// <summary>Applies the player's inputs to the machine.</summary>
    public DeviceInputs Inputs { get; private set; }

    /// <summary>The original dump.</summary>
    public byte[] Rom { get; }

    /// <summary>Whether the saved session continued.</summary>
    public bool Resumed { get; }

    /// <summary>Seconds the game clock was advanced for the time away.</summary>
    public ulong AdvancedSeconds { get; }

    /// <summary>How long the last save held up emulation.</summary>
    public double LastSaveMilliseconds { get; private set; }

    private LocalSession(string savePath, DeviceSession opened, byte[] rom)
    {
        _savePath = savePath;
        Session = opened;
        Controls = opened.Controls;
        Resumed = opened.Resumed;
        Rom = rom;
        Inputs = new DeviceInputs(Machine, Controls);
        if (Resumed && Session.OfflineSeconds(HostSeconds()) is { } away and > 0)
        {
            Session.AdvanceRtcSeconds(away);
            AdvancedSeconds = away;
        }
    }

    /// <summary>Opens a game, continuing its stored save or <paramref name="importedSave"/>, which then replaces it.</summary>
    public static LocalSession Open(string saveDirectory, byte[] rom, DeviceProfileCatalog catalog, string profile, byte[]? importedSave = null)
    {
        HandheldControls controls = catalog.Resolve(rom, profile);
        string path = Path.Combine(saveDirectory, Convert.ToHexString(SHA256.HashData(rom)) + ".sav");
        byte[]? save = importedSave ?? (File.Exists(path) ? File.ReadAllBytes(path) : null);
        DeviceSession opened = DeviceSession.Open(rom, controls, save);
        if (importedSave is not null)
        {
            Store(path, importedSave);
        }
        return new LocalSession(path, opened, rom);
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

    /// <summary>Saves the session and returns the save container.</summary>
    public byte[] Save()
    {
        long started = Stopwatch.GetTimestamp();
        byte[] container = Session.CreateSaveContainer(HostSeconds());
        Store(container);
        LastSaveMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        return container;
    }

    /// <summary>The running session copied now, to encode over the next frames and then <see cref="Store(byte[])"/>.</summary>
    public SaveCapture BeginSave()
    {
        long started = Stopwatch.GetTimestamp();
        SaveCapture capture = Session.CaptureSave(HostSeconds());
        LastSaveMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        return capture;
    }

    /// <summary>Replace the game's save file with a container.</summary>
    public void Store(byte[] container)
    {
        Store(_savePath, container);
    }

    /// <summary>The status line after opening, as the browser host words it.</summary>
    public string StartStatus()
    {
        if (!Resumed)
        {
            return Controls.Cartridge == CartridgeFormat.Nand
                ? "Starting from NAND. The screen stays dark during EEPROM initialization."
                : "Started.";
        }
        return AdvancedSeconds > 0
            ? $"Resumed; the clock advanced {TimeSpan.FromSeconds(AdvancedSeconds):g} for time away."
            : "Resumed.";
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
