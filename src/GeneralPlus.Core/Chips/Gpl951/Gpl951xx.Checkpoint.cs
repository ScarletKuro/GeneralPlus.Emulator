// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of Machine::session_state/save_session/restore_session in src/machine.cpp.
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Peripherals.Sound;
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl951;

public sealed partial class Gpl951xx
{
    /// <summary>
    /// Bytes before the checkpoint payload: magic, version, ROM identity,
    /// flash hash, payload length and payload hash.
    /// </summary>
    public const int CheckpointHeaderSize = CheckpointFile.HeaderSize;

    /// <summary>Largest checkpoint file, header included, that a restore accepts.</summary>
    /// <remarks>The largest picture takes 640 x 480 pixels, and a second time when a board turns it and a horizontal blank has drawn part of the next one.</remarks>
    public const int MaximumCheckpointSize = (2 * 1024 * 1024) + (640 * 480 * sizeof(uint));

    private static ReadOnlySpan<byte> CheckpointMagic => "CHIIRESM"u8;

    // The current layout, whose DAC levels follow the sample format firmware selects.
    private const uint CheckpointVersion = 14;

    // The first layout holding the LCD bus, microphone conversions and card slot.
    private const uint CardCheckpointVersion = 10;

    // The first layout ending with the board identity.
    private const uint BoardCheckpointVersion = 11;

    // The first layout recording the motion sensor's model and connection, and the NFC reader.
    private const uint SensorCheckpointVersion = 12;

    // The first layout recording the seedable random numbers and the lines a horizontal blank has drawn.
    private const uint RasterCheckpointVersion = 13;

    // The layouts tagged releases wrote (1.0.0-3.0.0, 3.1.0, 3.2.0-3.4.0,
    // 4.0.0-preview.1-3 and 4.0.0-preview.4), which restore still reads. Other numbers were development layouts, rejected rather than misread.
    internal static readonly uint[] ReleasedCheckpointVersions = 
        [6, CardCheckpointVersion, BoardCheckpointVersion, SensorCheckpointVersion, RasterCheckpointVersion];

    /// <summary>
    /// The host's identity for the board wiring this machine runs on: straps,
    /// flash chip, display and attached devices. Checkpoints record it, and a
    /// restore sets it to the recorded value, so a host can tell whether a
    /// checkpoint came from the same board; zero when unknown, as for
    /// checkpoints written before it was recorded. The emulator gives it no meaning.
    /// </summary>
    public ulong BoardIdentity { get; set; }

    /// <summary>Serializes machine state for diagnostic hashing, without hashing the flash image.</summary>
    /// <remarks>This is an opaque diagnostic payload, not a save format. Hash flash and frame outputs separately.</remarks>
    public byte[] CreateDiagnosticState()
    {
        SynchronizePeripherals();
        using var payload = new SessionArchive();
        ArchiveState(payload, CheckpointVersion);
        payload.Values(Buttons);
        payload.Values(_inputDefaults);
        payload.I16(MicrophoneSample);
        payload.U16(CapacitiveTouchMask);
        // A card's contents are not checkpoint state, but they are machine state.
        if (RemovableFlash is { } card)
        {
            payload.Values(card.Data.ToArray());
        }
        return payload.ToArray();
    }

    /// <summary>
    /// Serialize the complete machine state at the current time into a
    /// checkpoint file bound to the loaded ROM and current flash contents.
    /// </summary>
    public byte[] CreateCheckpoint()
    {
        return CreateCheckpoint(CheckpointVersion);
    }

    /// <summary>A checkpoint in a given layout; tests write the released ones to check they still restore.</summary>
    internal byte[] CreateCheckpoint(uint version)
    {
        SynchronizePeripherals();
        using var payload = new SessionArchive();
        ArchiveState(payload, version);
        if (version >= BoardCheckpointVersion)
        {
            payload.U64(BoardIdentity);
        }
        return CheckpointFile.Create(CheckpointMagic, version, _romIdentity,
            PersistenceHash.Compute(Bus.Flash.Data.Span), payload.Written);
    }

    /// <summary>A checkpoint of this moment that still lacks the hashes of the flash contents and of its state.</summary>
    internal byte[] CaptureCheckpoint()
    {
        SynchronizePeripherals();
        using var payload = new SessionArchive();
        ArchiveState(payload, CheckpointVersion);
        payload.U64(BoardIdentity);
        return CheckpointFile.Begin(CheckpointMagic, CheckpointVersion, _romIdentity, payload.Written);
    }

    /// <summary>
    /// Restore machine state from a checkpoint created for the same ROM and
    /// flash contents; on failure the previous state is kept.
    /// </summary>
    /// <param name="file">The checkpoint file, header included.</param>
    /// <param name="error">Why the checkpoint was rejected, or null on success.</param>
    /// <returns>True when the checkpoint was restored.</returns>
    public bool TryRestoreCheckpoint(ReadOnlySpan<byte> file, [NotNullWhen(false)] out string? error)
    {
        SynchronizePeripherals();
        try
        {
            return RestoreCheckpoint(file, out error);
        }
        finally
        {
            // Restored (or rolled back) state is complete at its own time.
            _peripheralTime = Cycles;
            _inputsRestUntil = 0;
            Cpu.ClockChangePending = false;
            // The clock registers decide the CPU clock; a session saved under
            // an older reading of them resumes at the clock they select now.
            SetCpuClockFrequency(CpuClockHz);
            _loops.Cancel();
            UpdateBootRegionState();
            ScheduleNextEvent();
        }
    }

    /// <summary>
    /// The BIOS image a checkpoint holds, or nothing when it was started without one. Decodes the
    /// checkpoint into this machine, which is not usable afterwards.
    /// </summary>
    /// <exception cref="InvalidDataException">The file is not a checkpoint this machine can read.</exception>
    internal byte[] ReadCheckpointBootRom(ReadOnlySpan<byte> file)
    {
        uint version = ReadSupportedVersion(file);
        using var state = new SessionArchive(file[CheckpointFile.HeaderSize..]);
        ArchiveState(state, version);
        ReadOnlySpan<ushort> region = _memory.AsSpan(0x8000, MemoryBus.BootRomSize / sizeof(ushort));
        if (region.IndexOfAnyExcept((ushort)0) < 0)
        {
            return [];
        }
        var image = new byte[MemoryBus.BootRomSize];
        for (int word = 0; word < region.Length; word++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(word * sizeof(ushort)), region[word]);
        }
        return image;
    }

    private static uint ReadSupportedVersion(ReadOnlySpan<byte> file)
    {
        uint version = CheckpointFile.ReadVersion(file, CheckpointMagic, MaximumCheckpointSize);
        if (version != CheckpointVersion && !ReleasedCheckpointVersions.Contains(version))
        {
            throw new InvalidDataException("Session version is incompatible.");
        }
        return version;
    }

    private bool RestoreCheckpoint(ReadOnlySpan<byte> file, [NotNullWhen(false)] out string? error)
    {
        using var backupArchive = new SessionArchive();
        uint backupVersion = CheckpointVersion;
        // The backup keeps the card's identity only; a rollback reattaches this chip.
        SpiFlash? liveCard = RemovableFlash;
        string liveCardHash = RemovableFlashHash;
        string liveCardName = RemovableFlashName;
        // Without a card the backup omits the slot's wiring; a rollback restores it from here.
        RemovableFlashSlot liveSlot = CaptureRemovableFlashSlot();
        ArchiveState(backupArchive, backupVersion);
        byte[] backup = backupArchive.ToArray();
        ushort[]? bootRom = BootMode == BootMode.ReferenceRom ? _memory[0x8000..0x9000] : null;
        error = null;
        try
        {
            uint version = ReadSupportedVersion(file);
            ReadOnlySpan<byte> payload = CheckpointFile.ReadState(file, _romIdentity,
                PersistenceHash.Compute(Bus.Flash.Data.Span));
            using var input = new SessionArchive(payload);
            ArchiveState(input, version);
            ulong board = version >= BoardCheckpointVersion ? input.U64(0) : 0;
            if (!input.Finished || _nextFrame <= Cycles || _nextFrame - Cycles > FrameCycles
                || _nextSample <= Cycles || _nextSample - Cycles > SampleTicks
                || Rtc.CycleRemainder >= TimebaseHz || !Bus.ValidSessionBanks()
                || !ValidClockState() || (Sound is SpgSoundProcessor { } sound && !sound.ValidState())
                || (Waiting && Sleeping)
                || !Cpu.ValidPipeline)
            {
                throw new InvalidDataException("Invalid session hardware state.");
            }

            // ROM is supplied by the destination, not mutable session state.
            // BIOS-free checkpoints use the same native layout with an empty
            // boot region; importing one must not erase a reference BIOS.
            if (bootRom is not null && _memory.AsSpan(0x8000, 4096).IndexOfAnyExcept((ushort)0) < 0)
            {
                bootRom.CopyTo(_memory, 0x8000);
            }
            _inputDefaults.CopyTo(Buttons, 0);
            BoardIdentity = board;
            Audio.Clear();
            Video.Reset();
            return true;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or ArgumentException or OverflowException)
        {
            using var rollback = new SessionArchive(backup);
            ArchiveState(rollback, backupVersion);
            RestoreRemovableFlashSlot(liveSlot);
            ReattachRemovableFlash(liveCard, liveCardHash, liveCardName);
            error = exception.Message;
            return false;
        }
    }

    /// <summary>
    /// Earlier layouts recorded every DAC word as two's complement. A channel can hold such a level for as
    /// long as the game runs, since firmware sends silence once. Zero is taken for a DAC that
    /// has played nothing, and the format for the one in use now. Those layouts recorded neither, so an
    /// unsigned sample of zero, or a level sent before a format change, stays wrong until the next sample.
    /// </summary>
    private void CorrectReleasedDacLevels()
    {
        for (int channel = 0; channel < _dac.Length; channel++)
        {
            if (_dac[channel] != 0)
            {
                _dac[channel] = DacLevel((ushort)_dac[channel]);
            }
        }
    }

    /// <summary>
    /// Writes or reads the machine state in the current layout or a released
    /// one. Version 6 also held four unused reference CPU words and lacked the
    /// LCD bus, microphone FIFO and card slot.
    /// </summary>
    private void ArchiveState(SessionArchive archive, uint version)
    {
        bool first = version < CardCheckpointVersion;
        ArchiveMotion(archive, version);
        int width = archive.I32(PanelWidth);
        int height = archive.I32(PanelHeight);
        bool externalLcd = archive.Boolean(UsesExternalLcd);
        // Keeps the configured bus width; the current layout restores the saved one below.
        ConfigureDisplay(width, height, externalLcd, LcdBusWidth == 8 ? 8 : 16);
        if (Sound is not SpgSoundProcessor sound)
        {
            throw new NotSupportedException("Checkpoints require the reference SPG sound processor.");
        }

        Cpu.ArchiveRegisters(archive);
        if (first)
        {
            // Recompiler scratch words and the cycle budget of the reference CPU.
            archive.U32(0);
            archive.U32(0);
            archive.U32(0);
            archive.I32(0);
        }
        Cpu.VectorBase = archive.U16(Cpu.VectorBase);

        archive.Values(_memory);
        archive.Values(Pixels);
        ArchiveHorizontalBlank(archive, stored: version >= RasterCheckpointVersion);
        archive.Values(Rtc.Registers);
        archive.Values(Adc);
        Cycles = archive.U64(Cycles);
        Instructions = archive.U64(Instructions);
        Frames = archive.U64(Frames);
        RomInstructions = archive.U64(RomInstructions);
        AudioWrites = archive.U64(AudioWrites);
        Sleeping = archive.Boolean(Sleeping);
        Rtc.ArchiveCounters(archive);
        _nextFrame = archive.U64(_nextFrame);
        _nextSample = archive.U64(_nextSample);
        archive.Values(_timerPhases);
        archive.Values(_timebasePhases);
        archive.Values(_dac);
        if (archive.Reading && version < CheckpointVersion)
        {
            CorrectReleasedDacLevels();
        }
        foreach (Queue<ushort> fifo in _dacFifos)
        {
            archive.Queue(fifo, 16);
        }
        Bus.Spi.ArchiveReceiveFifo(archive);
        Bus.Flash.ArchiveCommand(archive);
        archive.Values(_dma.Latched);
        _random.Archive(archive, stored: version >= RasterCheckpointVersion);
        Bus.ArchiveVideoStorage(archive);
        sound.Archive(archive);
        Cpu.ArchiveInterruptShiftBuffers(archive);
        _lcd?.Archive(archive);
        Cpu.ArchivePipeline(archive);
        _cpuClockRemainder = archive.U64(_cpuClockRemainder);
        _cpuClockDenominator = archive.U64(_cpuClockDenominator);
        Waiting = archive.Boolean(Waiting);
        if (first)
        {
            if (archive.Reading)
            {
                _lcd?.ResetBus();
                DiscardMicrophoneConversions();
                EjectRemovableFlash();
                NfcReader?.Reset();
            }
            return;
        }
        _lcd?.ArchiveBus(archive);
        ArchiveMicrophoneConversions(archive);
        if (archive.Boolean(HasRemovableFlashState))
        {
            ArchiveRemovableFlash(archive);
        }
        else if (archive.Reading)
        {
            EjectRemovableFlash();
        }
        sound.ArchiveCompressor(archive, stored: version >= SensorCheckpointVersion);
        if (version >= SensorCheckpointVersion)
        {
            ArchiveNfcReader(archive);
        }
        else if (archive.Reading)
        {
            NfcReader?.Reset();
        }
    }
}
