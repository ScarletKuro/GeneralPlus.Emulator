// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl162;

public sealed partial class Gpl162xx
{
    /// <summary>Largest checkpoint, header included, that a restore accepts: all memory used, and room for the rest.</summary>
    public const int MaximumCheckpointSize = 9 * 1024 * 1024;

    // The current layout, which records the seedable random numbers and the lines a horizontal blank has drawn.
    private const uint CheckpointVersion = 4;
    // The first layout where layer 3's rotation has a bank of its own (its words were in the line
    // table's) and sound channels 16-31 play.
    private const uint BankCheckpointVersion = 3;
    // The layouts tagged releases wrote (4.0.0-preview.1-2 and 4.0.0-preview.3), which restore still reads.
    internal static readonly uint[] ReleasedCheckpointVersions = [2, BankCheckpointVersion];
    // On-chip RAM, registers and vectors end here; the external RAM follows.
    private const int InternalWords = 0x10000;
    private const int DiagnosticPageWords = 0x8000;
    private const long MaximumTimerPeriod = 65536L * 256 * ClockHz;
    // About 1100 years, far below where machine time would overflow.
    private const long MaximumVerticalBlanks = 1L << 41;
    private static ReadOnlySpan<byte> CheckpointMagic => "GPL162CP"u8;
    // Hashed while opening the image, which can be tens of megabytes, rather than in the first save.
    private readonly ulong _romIdentity;

    /// <inheritdoc/>
    public ulong BoardIdentity { get; set; }

    private Span<ushort> ExternalMemory => _memory.AsSpan(InternalWords..(int)ExternalEnd);

    private ulong StorageIdentity
    {
        get
        {
            ReadOnlySpan<byte> storage = _eeprom is null ? CaptureFlashChanges() : _eeprom.Contents;
            return storage.IsEmpty ? 0 : PersistenceHash.Compute(storage);
        }
    }

    /// <inheritdoc/>
    public byte[] CreateCheckpoint()
    {
        return CreateCheckpoint(CheckpointVersion);
    }

    /// <summary>Creates a checkpoint in the layout of a released version, to test that it still loads.</summary>
    internal byte[] CreateCheckpoint(uint version)
    {
        using var state = new SessionArchive();
        ArchiveState(state, version);
        state.U64(BoardIdentity);
        return CheckpointFile.Create(CheckpointMagic, version, _romIdentity, StorageIdentity, state.Written);
    }

    /// <summary>A checkpoint of this moment whose state is still to be hashed with <see cref="CheckpointFile.HashState"/>.</summary>
    internal byte[] CaptureCheckpoint()
    {
        using var state = new SessionArchive();
        ArchiveState(state);
        state.U64(BoardIdentity);
        byte[] file = CheckpointFile.Begin(CheckpointMagic, CheckpointVersion, _romIdentity, state.Written);
        CheckpointFile.SetStorage(file, StorageIdentity);
        return file;
    }

    /// <inheritdoc/>
    /// <remarks>External memory is represented by hashes, which keeps per-frame comparison affordable.</remarks>
    public byte[] CreateDiagnosticState()
    {
        using var state = new SessionArchive();
        ArchiveInternalState(state);
        if (!_readOnlyExternal)
        {
            ArchivePageHashes(state, ExternalMemory);
        }
        else if (_externalRamWords != 0)
        {
            ArchivePageHashes(state, ExternalRam);
        }
        state.Values(Buttons);
        return state.ToArray();
    }

    private static void ArchivePageHashes(SessionArchive state, ReadOnlySpan<ushort> words)
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        for (int start = 0; start < words.Length; start += DiagnosticPageWords)
        {
            ReadOnlySpan<ushort> page = words.Slice(start, Math.Min(DiagnosticPageWords, words.Length - start));
            bool used = state.Boolean(page.ContainsAnyExcept((ushort)0));
            if (used)
            {
                SHA256.HashData(MemoryMarshal.AsBytes(page), hash);
                state.Values(MemoryMarshal.Cast<byte, uint>(hash));
            }
        }
    }

    /// <inheritdoc/>
    public bool TryRestoreCheckpoint(ReadOnlySpan<byte> file, [NotNullWhen(false)] out string? error)
    {
        using var backup = new SessionArchive();
        ArchiveState(backup);
        try
        {
            uint version = CheckpointFile.ReadVersion(file, CheckpointMagic, MaximumCheckpointSize);
            if (version != CheckpointVersion && !ReleasedCheckpointVersions.Contains(version))
            {
                throw new InvalidDataException("Session version is incompatible.");
            }
            using var state = new SessionArchive(CheckpointFile.ReadState(file, _romIdentity, StorageIdentity));
            ArchiveState(state, version);
            ulong board = state.U64(0);
            if (!state.Finished || !ValidTime() || !_sound.ValidState() || !Cpu.ValidPipeline)
            {
                throw new InvalidDataException("Invalid session hardware state.");
            }
            _loops.Cancel();
            BoardIdentity = board;
            Audio.Clear();
            _steppedFrame = false;
            _unmodelled.Clear();
            _renderer.Reset();
            // The visible frame is a function of the restored state.
            Render();
            error = null;
            return true;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException)
        {
            using var previous = new SessionArchive(backup.ToArray());
            ArchiveState(previous);
            error = exception.Message;
            return false;
        }
        finally
        {
            InputsRestUntil = 0;
            SelectCodeBank();
            Cpu.InvalidateDecodedBlocks();
        }
    }

    private void ArchiveState(SessionArchive archive, uint version = CheckpointVersion)
    {
        ArchiveInternalState(archive, version);
        if (!_readOnlyExternal)
        {
            archive.SparseWords(ExternalMemory);
            return;
        }
        if (_externalRamWords != 0)
        {
            if (archive.Reading)
            {
                MapExternalRam();
            }
            archive.SparseWords(ExternalRam);
        }
        if (archive.Reading)
        {
            UpdateRomBank();
            ResumeRomBlocks();
        }
    }

    /// <summary>Everything but external memory, persistent storage and what the host supplies.</summary>
    private void ArchiveInternalState(SessionArchive archive, uint version = CheckpointVersion)
    {
        Cpu.ArchiveRegisters(archive);
        Cpu.ArchiveInterruptShiftBuffers(archive);
        Cpu.ArchivePipeline(archive);
        Cpu.PendingCycles = archive.I64(Cpu.PendingCycles);
        Cpu.EventCycleBudget = archive.I64(Cpu.EventCycleBudget);
        Cpu.InstructionCount = archive.U64(Cpu.InstructionCount);
        Cpu.RomInstructionCount = archive.U64(Cpu.RomInstructionCount);
        archive.SparseWords(_memory.AsSpan(0, InternalWords));
        archive.Values(_palette);
        archive.Values(_sprites);
        if (version >= BankCheckpointVersion)
        {
            archive.Values(_rotationTable);
            // Released saves hold a second bank of the line widths too, which the chip does not have.
            archive.Values(new ushort[_rotationTable.Length]);
        }
        else if (archive.Reading)
        {
            _memory.AsSpan((int)LineTables, _rotationTable.Length).CopyTo(_rotationTable);
        }
        _random.Archive(archive, stored: version >= CheckpointVersion);
        ArchiveHorizontalBlank(archive, stored: version >= CheckpointVersion);
        VerticalBlanks = archive.I64(VerticalBlanks);
        archive.Values(_timerPhases);
        archive.Values(_timebasePhases);
        _timerTime = archive.I64(_timerTime);
        _dma.ArchiveInterruptMask(archive);
        _externalLevel = archive.Boolean(_externalLevel);
        _externalPending = archive.Boolean(_externalPending);
        _dma.Archive(archive);
        _nand?.Archive(archive);
        _sound.Archive(archive);
        _sound.ArchiveCompressor(archive, stored: true);
        _sound.ArchiveUpperChannels(archive, stored: version >= BankCheckpointVersion,
            _memory.AsSpan((int)UpperSoundControls, (int)(SoundControlsEnd + 1 - UpperSoundControls)));
        _dacA.Archive(archive);
        _dacB.Archive(archive);
        _soundTime = archive.I64(_soundTime);
        _dacPhase = archive.I64(_dacPhase);
        NandReads = archive.I64(NandReads);
        DmaTransfers = archive.I64(DmaTransfers);
        ArchiveEeprom(archive);
        ArchiveBlinker(archive);
        ArchiveChallengeChip(archive);
        ArchiveCounterChip(archive);
        _lcd?.Archive(archive);
        _services?.Archive(archive);
        ArchiveSpi(archive);
        ArchiveCachedLine(archive);
        if (archive.Reading)
        {
            // Both are always handled together.
            _blankTime = _horizontalBlankTime;
            SyncInfraredLed();
            RestoreConversion();
        }
    }

    /// <summary>Whether restored clocks are ones the chip can reach; others would stall it catching up.</summary>
    private bool ValidTime()
    {
        long now = Cpu.PendingCycles;
        if (VerticalBlanks is < 0 or > MaximumVerticalBlanks)
        {
            return false;
        }
        long blank = VerticalBlanks * FramePeriod;
        return now >= blank && now < blank + (2 * FramePeriod)
            && Cpu.EventCycleBudget >= 0 && Cpu.EventCycleBudget <= blank + FramePeriod
            && IsRecent(_timerTime, now) && IsRecent(_soundTime, now) && IsRecent(_horizontalBlankTime, now)
            && _timerPhases.All(IsTimerPhase) && _timebasePhases.All(IsTimerPhase)
            && _dacPhase >= 0 && _dacPhase < DacClock().Period
            && ValidBlinker();
    }

    private static bool IsRecent(long time, long now) => time <= now && now - time <= 2 * FramePeriod;

    private static bool IsTimerPhase(long phase) => phase is >= 0 and < MaximumTimerPeriod;
}
