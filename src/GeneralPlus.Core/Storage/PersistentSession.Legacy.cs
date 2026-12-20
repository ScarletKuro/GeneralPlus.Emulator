// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951xx;

namespace GeneralPlus.Core.Storage;

public sealed partial class PersistentSession
{
    private void LoadLegacyFiles(string save, int flashLength)
    {
        if (File.Exists(save))
        {
            Machine.Bus.Flash.LoadPersistentImage(ReadExact(save, flashLength));
        }
        if (File.Exists(save + ".rtc"))
        {
            Machine.Rtc.ImportPersistentState(ReadExact(save + ".rtc", 264));
        }
        if (File.Exists(save + ".clock"))
        {
            LoadClock(save + ".clock");
        }
        if (File.Exists(save + ".resume"))
        {
            var file = new FileInfo(save + ".resume");
            if (file.Length < Gpl951xx.CheckpointHeaderSize || file.Length > Gpl951xx.MaximumCheckpointSize)
            {
                _checkpointLoadError = "Legacy checkpoint length is invalid.";
            }
            else
            {
                _checkpoint = File.ReadAllBytes(file.FullName);
            }
        }
    }

    internal static void MigrateLegacy(string? bootPath, string gamePath, string legacyPath, string outputPath)
    {
        string source = Path.GetFullPath(legacyPath);
        string destination = Path.GetFullPath(outputPath);
        ProtectSources(bootPath is null ? null : Path.GetFullPath(bootPath), Path.GetFullPath(gamePath), destination);
        StringComparison comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        foreach (string suffix in new[] { "", ".rtc", ".clock", ".resume" })
        {
            if (string.Equals(destination, source + suffix, comparison))
            {
                throw new ArgumentException("Migration output must be separate from the legacy save files.");
            }
        }
        if (File.Exists(destination) || Directory.Exists(destination))
        {
            throw new IOException("Migration output already exists. Choose a new destination.");
        }
        if (!File.Exists(source) && !File.Exists(source + ".rtc") && !File.Exists(source + ".resume"))
        {
            throw new FileNotFoundException("No legacy flash, RTC or resume save was found.", source);
        }
        if (File.Exists(source) && SaveContainer.IsContainer(source))
        {
            throw new InvalidDataException("The input is a save container, not a legacy save.");
        }

        BootMode mode = bootPath is null ? BootMode.Independent : BootMode.ReferenceRom;
        PersistentSession imported = LoadCore(bootPath, gamePath, source, mode, legacyFiles: true);
        if (imported.ClockWarning is not null || imported._checkpointLoadError is not null)
        {
            throw new InvalidDataException(imported.ClockWarning ?? imported._checkpointLoadError);
        }
        byte[] checkpoint = imported._checkpoint;
        byte[] legacyRtc = imported.Machine.Rtc.ExportPersistentState();
        if (checkpoint.Length != 0 && !imported.RestoreSession())
        {
            throw new InvalidDataException($"Cannot migrate the running checkpoint: {imported.LastRestoreError}");
        }
        byte[] rtc = imported.Machine.Rtc.ExportPersistentState();
        bool rtcMismatch = checkpoint.Length != 0 && File.Exists(source + ".rtc")
            && !legacyRtc.AsSpan().SequenceEqual(rtc);
        bool clockMismatch = imported._savedHostSeconds.HasValue
            && PersistenceHash.Compute(rtc) != imported._savedRtcHash;
        if (rtcMismatch || clockMismatch)
        {
            throw new InvalidDataException("Legacy RTC and resume checkpoint disagree; refusing to discard saved clock state.");
        }
        byte[] container = SaveContainer.Encode(imported._originalFlash, imported.Machine.Bus.Flash.Data.Span,
            rtc, checkpoint, imported._savedHostSeconds, imported._sourceHash);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        AtomicFile.Write(destination, container, overwrite: false);
    }
}
