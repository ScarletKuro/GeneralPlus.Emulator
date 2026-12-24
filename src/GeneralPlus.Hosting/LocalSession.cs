// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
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

    // Not a .sav file, which would be taken for the game's save.
    private string PreviousSavePath => _savePath + ".bak";

    /// <summary>Whether the save that the last import replaced is kept.</summary>
    public bool HasPreviousSave => File.Exists(PreviousSavePath);

    /// <summary>The opened device with its storage.</summary>
    public DeviceSession Session { get; }

    /// <summary>The running machine.</summary>
    public IMachine Machine => Session.Machine;

    /// <summary>The board's controls.</summary>
    public HandheldControls Controls { get; private set; }

    /// <summary>Applies the player's inputs to the machine.</summary>
    public DeviceInputs Inputs { get; private set; }

    /// <summary>The ROM file's name, after which the save is named.</summary>
    public string RomName { get; }

    /// <summary>The original dump.</summary>
    public byte[] Rom { get; }

    /// <summary>Whether the saved session continued.</summary>
    public bool Resumed { get; }

    /// <summary>Seconds the game clock was advanced for the time away.</summary>
    public ulong AdvancedSeconds { get; }

    /// <summary>How long the last save held up emulation.</summary>
    public double LastSaveMilliseconds { get; private set; }

    /// <summary>The reference BIOS the game started from, or null.</summary>
    public byte[]? BootRom { get; }

    private LocalSession(string savePath, DeviceSession opened, string romName, byte[] rom, byte[]? bootRom)
    {
        _savePath = savePath;
        Session = opened;
        Controls = opened.Controls;
        Resumed = opened.Resumed;
        RomName = romName;
        Rom = rom;
        BootRom = bootRom;
        Inputs = new DeviceInputs(Machine, Controls);
        if (Resumed && Session.OfflineSeconds(HostSeconds()) is { } away and > 0)
        {
            Session.AdvanceRtcSeconds(away);
            AdvancedSeconds = away;
        }
    }

    /// <summary>
    /// Opens the game in the ROM file <paramref name="romName"/>, continuing its stored save or <paramref name="importedSave"/>, which then
    /// replaces it. It starts through <paramref name="bootRom"/> if it can, and then has a save of
    /// its own: a running session continues only with the BIOS it was started from.
    /// </summary>
    public static LocalSession Open(string saveDirectory, string romName, byte[] rom, DeviceProfileCatalog catalog, string profile,
        byte[]? importedSave = null, byte[]? bootRom = null, LocalSession? replaced = null)
    {
        if (bootRom is not null && !catalog.AcceptsBootRom(rom, profile))
        {
            bootRom = null;
        }
        HandheldControls controls = catalog.Resolve(rom, profile, bootRom is not null);
        string path = SaveFolder.PathFor(saveDirectory, romName, rom, bootRom);
        byte[]? save = importedSave ?? (File.Exists(path) ? File.ReadAllBytes(path) : null);
        DeviceSession opened = DeviceSession.Open(rom, controls, save, bootRom: bootRom);
        var session = new LocalSession(path, opened, romName, rom, bootRom);
        if (importedSave is not null)
        {
            session.Import(replaced);
        }
        return session;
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
        AtomicFile.Write(_savePath, container);
    }

    /// <summary>The status line after opening, as the browser host words it.</summary>
    public string StartStatus()
    {
        if (!Resumed)
        {
            return Controls.Cartridge == CartridgeFormat.Nand
                ? "Starting from NAND. The screen stays dark during EEPROM initialization."
                : BootRom is null ? "Started." : "Started from the BIOS.";
        }
        return AdvancedSeconds > 0
            ? $"Resumed; the clock advanced {TimeSpan.FromSeconds(AdvancedSeconds):g} for time away."
            : "Resumed.";
    }

    /// <summary>The save the last import replaced, or null when there is none.</summary>
    public byte[]? LoadPreviousSave()
    {
        return HasPreviousSave ? File.ReadAllBytes(PreviousSavePath) : null;
    }

    // Stores an imported save in place of the running session's, which is kept.
    private void Import(LocalSession? replaced)
    {
        byte[]? earlier = LoadPreviousSave();
        if (replaced is not null)
        {
            AtomicFile.Write(PreviousSavePath, replaced.Session.CreateSaveContainer(HostSeconds()));
        }
        try
        {
            // Saved anew: the import may come from a session that was started another way.
            Save();
        }
        catch (Exception) when (replaced is not null && earlier is not null)
        {
            // The import is off. The earlier save may be the only copy, when it was what was being restored.
            AtomicFile.Write(PreviousSavePath, earlier);
            throw;
        }
    }

    private static long HostSeconds()
    {
        return DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    }
}
