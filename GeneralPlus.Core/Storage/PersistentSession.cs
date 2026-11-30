// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of Machine::load/save/save_session/restore_session/offline_seconds.
using GeneralPlus.Core.Hardware;

namespace GeneralPlus.Core.Storage;

/// <summary>Native-compatible file storage. Host timestamps are explicitly supplied by the caller.</summary>
public sealed partial class PersistentSession
{
    private readonly string? _savePath;
    private long? _savedHostSeconds;
    private ulong _savedRtcHash;

    public Gpl951xx Machine { get; }
    public string? ClockWarning { get; private set; }
    public string? LastRestoreError { get; private set; }

    private PersistentSession(Gpl951xx machine, string? savePath)
    {
        Machine = machine;
        _savePath = savePath;
    }

    public static PersistentSession Load(string bootPath, string gamePath, string? savePath = null)
    {
        ArgumentNullException.ThrowIfNull(bootPath);
        return LoadCore(bootPath, gamePath, savePath, BootMode.ReferenceRom);
    }

    public void Save(long hostSeconds)
    {
        if (_savePath is null)
        {
            return;
        }
        if (Machine.Bus.Flash.Dirty)
        {
            AtomicFile.Write(_savePath, Machine.Bus.Flash.Data.Span);
            Machine.Bus.Flash.MarkSaved();
        }

        byte[] rtc = Machine.Rtc.ExportPersistentState();
        AtomicFile.Write(_savePath + ".rtc", rtc);
        using var clock = new SessionArchive();
        clock.Values("CHIIHOST"u8.ToArray());
        ulong rtcHash = PersistenceHash.Compute(rtc);
        clock.I64(hostSeconds);
        clock.U64(rtcHash);
        clock.U64(PersistenceHash.Compute(clock.ToArray()));
        AtomicFile.Write(_savePath + ".clock", clock.ToArray());
        _savedHostSeconds = hostSeconds;
        _savedRtcHash = rtcHash;
    }

    public void SaveSession(long hostSeconds)
    {
        if (_savePath is null)
        {
            return;
        }

        Save(hostSeconds);
        AtomicFile.Write(_savePath + ".resume", Machine.CreateCheckpoint());
    }

    public bool RestoreSession()
    {
        LastRestoreError = null;
        if (_savePath is null || !File.Exists(_savePath + ".resume"))
        {
            return false;
        }

        try
        {
            var file = new FileInfo(_savePath + ".resume");
            if (file.Length > Gpl951xx.MaximumCheckpointSize)
            {
                throw new InvalidDataException("Session exceeds maximum size.");
            }

            bool restored = Machine.TryRestoreCheckpoint(File.ReadAllBytes(file.FullName), out string? error);
            LastRestoreError = error;
            return restored;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            LastRestoreError = exception.Message;
            return false;
        }
    }

    public ulong? OfflineSeconds(long hostSeconds)
    {
        if (!_savedHostSeconds.HasValue || _savedRtcHash != PersistenceHash.Compute(Machine.Rtc.ExportPersistentState()))
        {
            return null;
        }
        if (hostSeconds <= _savedHostSeconds.Value)
        {
            return 0;
        }

        return (ulong)hostSeconds - (ulong)_savedHostSeconds.Value;
    }

    private void LoadClock(string path)
    {
        try
        {
            byte[] clock = ReadExact(path, 32);
            using var input = new SessionArchive(clock);
            var magic = new byte[8];
            input.Values(magic);
            long stamp = input.I64(0);
            ulong rtcHash = input.U64(0);
            ulong checksum = input.U64(0);
            if (!magic.AsSpan().SequenceEqual("CHIIHOST"u8) || stamp < 0
                || checksum != PersistenceHash.Compute(clock.AsSpan(0, 24))
                || rtcHash != PersistenceHash.Compute(Machine.Rtc.ExportPersistentState()))
            {
                throw new InvalidDataException("Clock timestamp does not match saved RTC.");
            }

            _savedHostSeconds = stamp;
            _savedRtcHash = rtcHash;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            ClockWarning = exception.Message;
        }
    }

    private static byte[] ReadExact(string path, int length)
    {
        var file = new FileInfo(path);
        if (file.Length != length)
        {
            throw new InvalidDataException($"{path}: expected {length} bytes, got {file.Length}.");
        }

        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.Length != length)
        {
            throw new InvalidDataException($"{path}: file length changed while reading.");
        }
        return bytes;
    }

    private static void ProtectSources(string? boot, string game, string save)
    {
        StringComparison comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        string[] outputs = [save, save + ".rtc", save + ".clock", save + ".resume"];
        foreach (string output in outputs)
        {
            if (string.Equals(output, boot, comparison) || string.Equals(output, game, comparison))
            {
                throw new ArgumentException("A save destination must not replace a source ROM.", nameof(save));
            }
        }
    }
}
