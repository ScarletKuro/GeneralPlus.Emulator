// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.SaveMigration;

/// <summary>
/// Converts a legacy save, a full flash image with optional <c>.rtc</c>,
/// <c>.clock</c> and <c>.resume</c> files beside it, without changing those files.
/// </summary>
public static class LegacySaveMigration
{
    private const int RtcSize = 264;
    private const int ClockSize = 32;
    private const int ClockChecksumOffset = 24;
    private static ReadOnlySpan<byte> ClockMagic => "CHIIHOST"u8;

    /// <summary>Writes a save container with the legacy save's contents.</summary>
    /// <param name="gamePath">SPI flash image the legacy save belongs to.</param>
    /// <param name="legacySavePath">Legacy flash save; the other files are looked up next to it by suffix.</param>
    /// <param name="outputPath">Destination container; it must not exist yet.</param>
    /// <param name="bootPath">Boot ROM used by the legacy session, or <see langword="null"/> for an independent-boot session.</param>
    /// <exception cref="InvalidDataException">The files are invalid or the RTC, clock and resume checkpoint disagree.</exception>
    public static void Migrate(string gamePath, string legacySavePath, string outputPath, string? bootPath = null)
    {
        string source = Path.GetFullPath(legacySavePath);
        string rtcPath = source + ".rtc";
        string clockPath = source + ".clock";
        string resumePath = source + ".resume";
        string destination = MigrationOutput.Validate(outputPath, source, rtcPath, clockPath, resumePath);
        if (!File.Exists(source) && !File.Exists(rtcPath) && !File.Exists(resumePath))
        {
            throw new FileNotFoundException("No legacy flash, RTC or resume save was found.", source);
        }
        if (File.Exists(source) && Version1Container.IsContainer(source))
        {
            throw new InvalidDataException("The input is a save container, not a legacy save.");
        }

        byte[] game = File.ReadAllBytes(gamePath);
        byte[]? boot = bootPath is null ? null : File.ReadAllBytes(bootPath);

        SpiSession fresh = Open(boot, game, null);
        byte[] flash = File.Exists(source)
            ? ReadExact(source, fresh.Machine.Bus.Flash.Data.Length)
            : fresh.Machine.Bus.Flash.Data.ToArray();
        byte[]? savedRtc = File.Exists(rtcPath) ? ReadExact(rtcPath, RtcSize) : null;
        byte[] checkpoint = File.Exists(resumePath) ? File.ReadAllBytes(resumePath) : [];
        if (File.Exists(resumePath) && checkpoint.Length < Gpl951xx.CheckpointHeaderSize)
        {
            throw new InvalidDataException("Legacy checkpoint length is invalid.");
        }

        // Loading checks the contents as the emulator will.
        SpiSession imported = Open(boot, game, SpiSession.CreateSave(game, flash,
            savedRtc ?? fresh.Machine.Rtc.ExportPersistentState(), checkpoint, hostSeconds: null));
        if (checkpoint.Length != 0 && !imported.RestoreSession())
        {
            throw new InvalidDataException($"Cannot migrate the running checkpoint: {imported.LastRestoreError}");
        }
        // A checkpoint holds the clock state too, and restoring it replaces the saved one.
        byte[] rtc = imported.Machine.Rtc.ExportPersistentState();
        if (checkpoint.Length != 0 && savedRtc is not null && !savedRtc.AsSpan().SequenceEqual(rtc))
        {
            throw new InvalidDataException("Legacy RTC and resume checkpoint disagree; refusing to discard saved clock state.");
        }
        long? hostSeconds = File.Exists(clockPath) ? ReadClock(clockPath, rtc) : null;
        MigrationOutput.Write(destination, SpiSession.CreateSave(game, flash, rtc, checkpoint, hostSeconds, boot));
    }

    private static SpiSession Open(byte[]? boot, byte[] game, byte[]? save)
    {
        return boot is null ? SpiSession.LoadIndependent(new RomImage(game), save) : SpiSession.Load(boot, new RomImage(game), save);
    }

    /// <summary>The host time in a <c>.clock</c> file, which also names the RTC state it was saved with.</summary>
    private static long ReadClock(string path, byte[] rtc)
    {
        byte[] clock = ReadExact(path, ClockSize);
        long seconds = BinaryPrimitives.ReadInt64LittleEndian(clock.AsSpan(8));
        if (!clock.AsSpan(0, 8).SequenceEqual(ClockMagic) || seconds < 0
            || BinaryPrimitives.ReadUInt64LittleEndian(clock.AsSpan(ClockChecksumOffset))
                != PersistenceHash.Compute(clock.AsSpan(0, ClockChecksumOffset))
            || BinaryPrimitives.ReadUInt64LittleEndian(clock.AsSpan(16)) != PersistenceHash.Compute(rtc))
        {
            throw new InvalidDataException("Clock timestamp does not match saved RTC.");
        }
        return seconds;
    }

    private static byte[] ReadExact(string path, int length)
    {
        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.Length != length)
        {
            throw new InvalidDataException($"{path}: expected {length} bytes, got {bytes.Length}.");
        }
        return bytes;
    }
}
