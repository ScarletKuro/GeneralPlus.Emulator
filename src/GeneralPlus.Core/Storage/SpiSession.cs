// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of Machine::load/save/save_session/restore_session/offline_seconds.
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Storage;

/// <summary>Compact single-file storage. Host timestamps are explicitly supplied by the caller.</summary>
public sealed partial class SpiSession : ICartridgeSession
{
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

    private SpiSession(Gpl951xx machine, byte[] originalFlash, byte[] sourceHash, ulong bootIdentity)
    {
        Machine = machine;
        _originalFlash = originalFlash;
        _sourceHash = sourceHash;
        _bootIdentity = bootIdentity;
    }

    /// <summary>Loads a cartridge that boots through the reference boot ROM, applying the save container if it exists.</summary>
    /// <param name="bootPath">Boot ROM image.</param>
    /// <param name="gamePath">SPI flash image.</param>
    /// <param name="savePath">Save container to read if it exists, or <see langword="null"/> to start without one.</param>
    /// <returns>A session whose machine has been reset.</returns>
    public static SpiSession Load(string bootPath, string gamePath, string? savePath = null)
    {
        ArgumentNullException.ThrowIfNull(bootPath);
        return LoadFile(new CartridgeFile(gamePath), bootPath, savePath);
    }

    /// <summary>
    /// Captures flash changes, RTC state and a checkpoint of the running machine
    /// as a save container. The session itself still resumes from the save it was opened with.
    /// </summary>
    /// <param name="hostSeconds">Host time in Unix seconds, recorded so the next load can measure time away; null when that is not wanted.</param>
    /// <returns>The container, in the same format as <c>.sav</c> files.</returns>
    public byte[] CreateSaveContainer(long? hostSeconds)
    {
        return CaptureSave(hostSeconds).Finish();
    }

    /// <inheritdoc/>
    public SaveCapture CaptureSave(long? hostSeconds)
    {
        // The checkpoint first: taking it brings the clock up to the present.
        byte[] checkpoint = Machine.CaptureCheckpoint();
        byte[] rtc = Machine.Rtc.ExportPersistentState();
        return new SaveCapture(SaveContainer.Capture(_originalFlash, Machine.Bus.Flash.Data.Span, rtc, checkpoint, true,
            hostSeconds, _sourceHash, _bootIdentity));
    }

    /// <summary>Resumes the machine from the checkpoint of the save it was opened with, if there is one.</summary>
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

    /// <summary>Host time elapsed since the save the session was opened with, for advancing the RTC by the time spent away.</summary>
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
}
