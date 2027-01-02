// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Hosting;

/// <summary>An opened game with its save in the app's storage, one file per game image.</summary>
public sealed partial class LocalSession : RunningSession
{
    private readonly string _savePath;

    /// <summary>The ROM file's name, after which the save is named.</summary>
    public string RomName { get; }

    /// <summary>The original dump.</summary>
    public RomImage Rom { get; }

    /// <summary>The reference BIOS the game started from, or null.</summary>
    public byte[]? BootRom { get; }

    private LocalSession(string savePath, DeviceSession opened, string romName, RomImage rom, byte[]? bootRom)
        : base(opened)
    {
        _savePath = savePath;
        RomName = romName;
        Rom = rom;
        BootRom = bootRom;
    }

    /// <summary>
    /// Opens the game in the ROM file <paramref name="romName"/>, continuing its stored save or <paramref name="importedSave"/>, which then
    /// replaces it. It starts through <paramref name="bootRom"/> if it can, and then has a save of
    /// its own: a running session continues only with the BIOS it was started from.
    /// </summary>
    public static LocalSession Open(string saveDirectory, string romName, RomImage rom, DeviceProfileCatalog catalog, string profile,
        byte[]? importedSave = null, byte[]? bootRom = null, LocalSession? replaced = null)
    {
        if (replaced is null && bootRom is not null && !catalog.AcceptsBootRom(rom, profile))
        {
            bootRom = null;
        }
        // A running game stays on its board, also when the profiles have changed since.
        HandheldControls controls = replaced?.Controls ?? catalog.Resolve(rom, profile, bootRom is not null);
        string path = SaveFolder.PathFor(saveDirectory, romName, rom, bootRom);
        FinishImport(path);
        byte[]? save = importedSave ?? (File.Exists(path) ? File.ReadAllBytes(path) : null);
        DeviceSession opened = DeviceSession.Open(rom, controls, save, bootRom: bootRom);
        var session = new LocalSession(path, opened, romName, rom, bootRom);
        if (importedSave is not null)
        {
            session.Import(replaced);
        }
        return session;
    }

    /// <summary>Saves the session and returns the save container.</summary>
    public byte[] Save()
    {
        long started = Stopwatch.GetTimestamp();
        byte[] container = Capture();
        Store(container);
        LastSaveMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        return container;
    }

    /// <summary>Replace the game's save file with a container.</summary>
    public void Store(byte[] container)
    {
        AtomicFile.Write(_savePath, container);
    }

    /// <inheritdoc/>
    public override string StartStatus()
    {
        return BootRom is not null && !Resumed ? "Started from the BIOS." : base.StartStatus();
    }
}
