// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of Machine::load/save/save_session/restore_session/offline_seconds.
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Storage;

/// <summary>Compact single-file storage. Host timestamps are explicitly supplied by the caller.</summary>
public sealed partial class SpiSession : ICartridgeSession
{
    private readonly string? _savePath;
    private readonly byte[] _originalFlash;
    private readonly byte[] _sourceHash;
    private readonly ulong _bootIdentity;
    private byte[] _checkpoint = [];
    private long? _savedHostSeconds;
    private ulong _savedRtcHash;

    /// <summary>The emulated machine, with the saved flash and RTC state already loaded.</summary>
    public Gpl951xx Machine { get; }

    IMachine ICartridgeSession.Machine => Machine;

    /// <summary>Whether the session was loaded from an existing save.</summary>
    public bool HasSave { get; private set; }

    /// <summary>Why the last <see cref="RestoreSession"/> call failed, or <see langword="null"/> if it succeeded or had no checkpoint.</summary>
    public string? LastRestoreError { get; private set; }

    private SpiSession(Gpl951xx machine, string? savePath, byte[] originalFlash, byte[] sourceHash, ulong bootIdentity)
    {
        Machine = machine;
        _savePath = savePath;
        _originalFlash = originalFlash;
        _sourceHash = sourceHash;
        _bootIdentity = bootIdentity;
    }

    /// <summary>Loads a cartridge that boots through the reference boot ROM, applying the save container if it exists.</summary>
    /// <param name="bootPath">Boot ROM image.</param>
    /// <param name="gamePath">SPI flash image.</param>
    /// <param name="savePath">Save container to read and later write, or <see langword="null"/> for an unsaved session.</param>
    /// <returns>A session whose machine has been reset.</returns>
    public static SpiSession Load(string bootPath, string gamePath, string? savePath = null)
    {
        ArgumentNullException.ThrowIfNull(bootPath);
        return LoadFile(new CartridgeFile(gamePath), bootPath, savePath);
    }

    /// <summary>Writes flash changes and RTC state without a running checkpoint, discarding any stored one; does nothing without a save path.</summary>
    /// <param name="hostSeconds">Host time in Unix seconds, recorded so the next load can measure time away.</param>
    public void Save(long hostSeconds)
    {
        if (_savePath is null)
        {
            return;
        }
        byte[] rtc = Machine.Rtc.ExportPersistentState();
        AtomicFile.Write(_savePath, SaveContainer.Encode(_originalFlash, Machine.Bus.Flash.Data.Span, rtc, [], hostSeconds, _sourceHash, _bootIdentity));
        RecordSaved([], hostSeconds, rtc);
    }

    /// <summary>Writes flash changes, RTC state and a checkpoint of the running machine; does nothing without a save path.</summary>
    /// <param name="hostSeconds">Host time in Unix seconds, recorded so the next load can measure time away.</param>
    public void SaveSession(long hostSeconds)
    {
        if (_savePath is null)
        {
            return;
        }

        // The checkpoint first: taking it brings the clock up to the present.
        byte[] checkpoint = Machine.CaptureCheckpoint();
        byte[] rtc = Machine.Rtc.ExportPersistentState();
        // Only a written file counts as saved.
        AtomicFile.Write(_savePath, new SaveCapture(Capture(rtc, checkpoint, hostSeconds)).Finish());
        RecordSaved(checkpoint, hostSeconds, rtc);
    }

    /// <summary>
    /// Captures flash changes, RTC state and a checkpoint of the running machine
    /// as a save container, for hosts that store saves themselves; the session
    /// then counts as saved, as after <see cref="SaveSession"/>.
    /// </summary>
    /// <param name="hostSeconds">Host time in Unix seconds, recorded so the next load can measure time away.</param>
    /// <returns>The container, in the same format as <c>.sav</c> files.</returns>
    public byte[] CreateSaveContainer(long hostSeconds)
    {
        return CaptureSave(hostSeconds).Finish();
    }

    /// <inheritdoc/>
    /// <remarks>The session counts as saved from here on; its stored checkpoint is replaced once encoded.</remarks>
    public SaveCapture CaptureSave(long hostSeconds)
    {
        // The checkpoint first: taking it brings the clock up to the present.
        byte[] checkpoint = Machine.CaptureCheckpoint();
        byte[] rtc = Machine.Rtc.ExportPersistentState();
        IEnumerable<byte[]?> steps = Capture(rtc, checkpoint, hostSeconds);
        RecordSaved(_checkpoint, hostSeconds, rtc);
        return new SaveCapture(KeepCheckpoint(steps, checkpoint));
    }

    /// <inheritdoc/>
    public void StoreSave(byte[] container)
    {
        if (_savePath is not null)
        {
            AtomicFile.Write(_savePath, container);
        }
    }

    /// <summary>Resumes the machine from the checkpoint stored in the save, if there is one.</summary>
    /// <returns><see langword="true"/> if the checkpoint was restored; on failure <see cref="LastRestoreError"/> says why.</returns>
    public bool RestoreSession()
    {
        LastRestoreError = null;
        if (_checkpoint.Length == 0)
        {
            return false;
        }

        try
        {
            bool restored = Machine.TryRestoreCheckpoint(_checkpoint, out string? error);
            LastRestoreError = error;
            return restored;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            LastRestoreError = exception.Message;
            return false;
        }
    }

    private IEnumerable<byte[]?> Capture(byte[] rtc, byte[] checkpoint, long hostSeconds)
    {
        return SaveContainer.Capture(_originalFlash, Machine.Bus.Flash.Data.Span, rtc, checkpoint, true, hostSeconds, _sourceHash, _bootIdentity);
    }

    private IEnumerable<byte[]?> KeepCheckpoint(IEnumerable<byte[]?> steps, byte[] checkpoint)
    {
        foreach (byte[]? step in steps)
        {
            if (step is not null)
            {
                _checkpoint = checkpoint;
            }
            yield return step;
        }
    }

    /// <summary>Makes a written save the reference for flash changes, resuming and time away.</summary>
    private void RecordSaved(byte[] checkpoint, long? hostSeconds, byte[] rtc)
    {
        Machine.Bus.Flash.MarkSaved();
        _checkpoint = checkpoint;
        _savedHostSeconds = hostSeconds;
        _savedRtcHash = PersistenceHash.Compute(rtc);
    }

    /// <summary>Host time elapsed since the last save, for advancing the RTC by the time spent away.</summary>
    /// <param name="hostSeconds">Current host time in Unix seconds.</param>
    /// <returns>
    /// Elapsed seconds, zero if the host clock went backwards, or <see langword="null"/>
    /// if no timestamp was saved or the RTC state no longer matches the one it was saved with.
    /// </returns>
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

    internal static byte[] ReadExact(string path, int length)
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

    internal static void ProtectSources(string? boot, string game, string save)
    {
        StringComparison comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        if (string.Equals(save, boot, comparison) || string.Equals(save, game, comparison))
        {
            throw new ArgumentException("A save destination must not replace a source ROM.", nameof(save));
        }
    }
}
