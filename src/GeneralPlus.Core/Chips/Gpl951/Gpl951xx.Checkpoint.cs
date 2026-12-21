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
    public const int CheckpointHeaderSize = 44;

    /// <summary>Largest checkpoint file, header included, that a restore accepts.</summary>
    public const int MaximumCheckpointSize = 2 * 1024 * 1024;

    // The current layout. Earlier numbers other than the released one were
    // development layouts; their sessions are rejected rather than misread.
    private const uint CheckpointVersion = 11;

    // The layout every released build wrote; restore still reads it.
    internal const uint ReleasedCheckpointVersion = 6;

    /// <summary>
    /// The host's identity for the board wiring this machine runs on: straps,
    /// flash chip, display and attached devices. Checkpoints record it, and a
    /// restore sets it to the recorded value, so a host can tell whether a
    /// checkpoint came from the same board; zero when unknown, as for
    /// checkpoints in the released layout. The emulator gives it no meaning.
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

    /// <summary>A checkpoint in a given layout; tests write the released one to check it still restores.</summary>
    internal byte[] CreateCheckpoint(uint version)
    {
        SynchronizePeripherals();
        using var payload = new SessionArchive();
        ArchiveState(payload, version);
        if (version != ReleasedCheckpointVersion)
        {
            payload.U64(BoardIdentity);
        }
        byte[] state = payload.ToArray();
        var file = new byte[CheckpointHeaderSize + state.Length];
        "CHIIRESM"u8.CopyTo(file);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(8), version);
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(12), _romIdentity);
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(20), PersistenceHash.Compute(Bus.Flash.Data.Span));
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(28), (ulong)state.Length);
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(36), PersistenceHash.Compute(state));
        state.CopyTo(file, CheckpointHeaderSize);
        return file;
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
            Cpu.ClockChangePending = false;
            // The clock registers decide the CPU clock; a session saved under
            // an older reading of them resumes at the clock they select now.
            SetCpuClockFrequency(CpuClockHz);
            CancelLoopRecording();
            UpdateBootRegionState();
            ScheduleNextEvent();
        }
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
            if (file.Length > MaximumCheckpointSize)
            {
                throw new InvalidDataException("Session exceeds maximum size.");
            }
            if (file.Length < CheckpointHeaderSize || !file[..8].SequenceEqual("CHIIRESM"u8))
            {
                throw new InvalidDataException("Session version is incompatible.");
            }

            uint version = BinaryPrimitives.ReadUInt32LittleEndian(file[8..]);
            if (version is not (ReleasedCheckpointVersion or CheckpointVersion))
            {
                throw new InvalidDataException("Session version is incompatible.");
            }
            if (BinaryPrimitives.ReadUInt64LittleEndian(file[12..]) != _romIdentity
                || BinaryPrimitives.ReadUInt64LittleEndian(file[20..]) != PersistenceHash.Compute(Bus.Flash.Data.Span))
            {
                throw new InvalidDataException("Session does not match the ROM or flash save.");
            }
            if (BinaryPrimitives.ReadUInt64LittleEndian(file[28..]) != (ulong)(file.Length - CheckpointHeaderSize))
            {
                throw new InvalidDataException("Invalid session length.");
            }

            ReadOnlySpan<byte> payload = file[CheckpointHeaderSize..];
            if (BinaryPrimitives.ReadUInt64LittleEndian(file[36..]) != PersistenceHash.Compute(payload))
            {
                throw new InvalidDataException("Session checksum failed.");
            }

            using var input = new SessionArchive(payload);
            ArchiveState(input, version);
            ulong board = version == ReleasedCheckpointVersion ? 0 : input.U64(0);
            if (!input.Finished || _nextFrame <= Cycles || _nextFrame - Cycles > FrameCycles
                || _nextSample <= Cycles || _nextSample - Cycles > 1000
                || Rtc.CycleRemainder >= TimebaseHz || !Bus.ValidSessionBanks()
                || !ValidClockState() || Sound is SpgSoundProcessor { } sound && !sound.ValidState()
                || (Waiting && Sleeping)
                || (Cpu.State.PipelineHazards | Cpu.State.PipelineOlderHazards) > PipelineHazards.All)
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
    /// Checkpoints store the register and effect parts of each pipeline
    /// hazard word separately: registers, older registers, effects, older effects.
    /// </summary>
    private static void ArchivePipeline(SessionArchive archive, ref CpuState state)
    {
        uint registers = archive.U32(state.PipelineHazards & PipelineHazards.Registers);
        uint olderRegisters = archive.U32(state.PipelineOlderHazards & PipelineHazards.Registers);
        uint effects = archive.U32(state.PipelineHazards >> PipelineHazards.EffectShift);
        uint olderEffects = archive.U32(state.PipelineOlderHazards >> PipelineHazards.EffectShift);
        state.PipelineHazards = CombineHazards(registers, effects);
        state.PipelineOlderHazards = CombineHazards(olderRegisters, olderEffects);
    }

    /// <summary>Out-of-range parts give a word above <see cref="PipelineHazards.All"/>, which restore rejects.</summary>
    private static uint CombineHazards(uint registers, uint effects)
    {
        if (registers > PipelineHazards.Registers || effects > PipelineHazards.All >> PipelineHazards.EffectShift)
        {
            return uint.MaxValue;
        }
        return registers | (effects << PipelineHazards.EffectShift);
    }

    /// <summary>
    /// Writes or reads the machine state in the current layout, or reads the
    /// released one (version 6), which also held four unused reference CPU
    /// words and lacked the LCD bus, microphone FIFO and card slot.
    /// </summary>
    private void ArchiveState(SessionArchive archive, uint version)
    {
        bool released = version == ReleasedCheckpointVersion;
        ArchiveMotion(archive);
        int width = archive.I32(PanelWidth);
        int height = archive.I32(PanelHeight);
        bool externalLcd = archive.Boolean(UsesExternalLcd);
        // Keeps the configured bus width; the current layout restores the saved one below.
        ConfigureDisplay(width, height, externalLcd, LcdBusWidth == 8 ? 8 : 16);
        if (Sound is not SpgSoundProcessor sound)
        {
            throw new NotSupportedException("Checkpoints require the reference SPG sound processor.");
        }

        ref CpuState state = ref Cpu.State;
        archive.Values(state.Registers);
        archive.Values(state.SecondaryBank);
        state.EnableIrq = archive.U32(state.EnableIrq);
        state.EnableFiq = archive.U32(state.EnableFiq);
        state.FirMove = archive.U32(state.FirMove);
        state.Fiq = archive.U32(state.Fiq);
        state.Irq = archive.U32(state.Irq);
        state.PendingInterrupts = archive.U32(state.PendingInterrupts);
        state.ShiftBuffer = archive.U32(state.ShiftBuffer);
        state.Aq = archive.U32(state.Aq);
        state.Fraction = archive.U32(state.Fraction);
        state.Bank = archive.U32(state.Bank);
        state.NestedInterrupts = archive.U32(state.NestedInterrupts);
        state.Priority = archive.U32(state.Priority);
        state.DivisionBit = archive.U32(state.DivisionBit);
        state.DivisionDividend = archive.U32(state.DivisionDividend);
        state.DivisionDivisor = archive.U32(state.DivisionDivisor);
        state.DivisionAccumulator = archive.U32(state.DivisionAccumulator);
        if (released)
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
        foreach (Queue<ushort> fifo in _dacFifos)
        {
            archive.Queue(fifo, 16);
        }
        Bus.Spi.ArchiveReceiveFifo(archive);
        Bus.Flash.ArchiveCommand(archive);
        archive.Values(_dma.Latched);
        _rng = archive.U32(_rng);
        Bus.ArchiveVideoStorage(archive);
        sound.Archive(archive);
        state.IrqShiftBuffer = archive.U32(state.IrqShiftBuffer);
        state.FiqShiftBuffer = archive.U32(state.FiqShiftBuffer);
        _lcd?.Archive(archive);
        ArchivePipeline(archive, ref state);
        _cpuClockRemainder = archive.U64(_cpuClockRemainder);
        _cpuClockDenominator = archive.U64(_cpuClockDenominator);
        Waiting = archive.Boolean(Waiting);
        if (released)
        {
            if (archive.Reading)
            {
                _lcd?.ResetBus();
                DiscardMicrophoneConversions();
                EjectRemovableFlash();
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
    }
}
