// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of Machine::session_state/save_session/restore_session in src/machine.cpp.
using System.Buffers.Binary;
using GeneralPlus.Core.Audio;
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Hardware;

public sealed partial class Gpl951xx
{
    /// <summary>
    /// Bytes before the checkpoint payload: magic, version, ROM identity,
    /// flash hash, payload length and payload hash.
    /// </summary>
    public const int CheckpointHeaderSize = 44;

    /// <summary>Largest checkpoint file, header included, that a restore accepts.</summary>
    public const int MaximumCheckpointSize = 2 * 1024 * 1024;

    private const uint CheckpointVersion = 8;

    // Version 9 adds a card slot's state, written only while a card is inserted
    // (or awaited), so sessions without one stay readable by older builds.
    private uint SavedCheckpointVersion => HasRemovableFlashState ? 9u : CheckpointVersion;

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
        // Only a host microphone signal fills the ADC FIFO; without one the
        // payload, and every trace hash, is unchanged.
        if (_storedConversions != 0)
        {
            ArchiveMicrophoneConversions(payload);
        }
        if (CapacitiveTouchMask != 0)
        {
            payload.U16(CapacitiveTouchMask);
        }
        if (HasRemovableFlashState)
        {
            ArchiveRemovableFlash(payload);
            if (RemovableFlash is { } card)
            {
                payload.Values(card.Data.ToArray());
            }
        }
        return payload.ToArray();
    }

    /// <summary>
    /// Serialize the complete machine state at the current time into a
    /// checkpoint file bound to the loaded ROM and current flash contents.
    /// </summary>
    public byte[] CreateCheckpoint()
    {
        SynchronizePeripherals();
        using var payload = new SessionArchive();
        uint version = SavedCheckpointVersion;
        ArchiveState(payload, version);
        ArchiveMicrophoneConversions(payload);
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
    public bool TryRestoreCheckpoint(ReadOnlySpan<byte> file, out string? error)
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
            CancelLoopRecording();
            UpdateBootRegionState();
            ScheduleNextEvent();
        }
    }

    private bool RestoreCheckpoint(ReadOnlySpan<byte> file, out string? error)
    {
        using var backupArchive = new SessionArchive();
        uint backupVersion = SavedCheckpointVersion;
        // The backup keeps the card's identity only; a rollback reattaches this chip.
        SpiFlash? liveCard = RemovableFlash;
        string liveCardHash = RemovableFlashHash;
        string liveCardName = RemovableFlashName;
        // Without a card the backup (version 8) omits the slot; a rollback restores it from here.
        RemovableFlashSlot liveSlot = CaptureRemovableFlashSlot();
        ArchiveState(backupArchive, backupVersion);
        ArchiveMicrophoneConversions(backupArchive);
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
            if (version is < 1 or > 9)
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
            if (version >= 8)
            {
                ArchiveMicrophoneConversions(input);
            }
            else
            {
                DiscardMicrophoneConversions();
            }
            if (version == 1)
            {
                Cpu.State.IrqShiftBuffer = 0;
                Cpu.State.FiqShiftBuffer = 0;
                if (Cpu.State.Fiq != 0)
                {
                    Cpu.State.FiqShiftBuffer = Cpu.State.ShiftBuffer;
                    Cpu.State.ShiftBuffer = 0;
                }
                else if (Cpu.State.Irq != 0 && Cpu.State.NestedInterrupts == 0)
                {
                    Cpu.State.IrqShiftBuffer = Cpu.State.ShiftBuffer;
                    Cpu.State.ShiftBuffer = 0;
                }
            }
            if (!input.Finished || _nextFrame <= Cycles || _nextFrame - Cycles > FrameCycles
                || _nextSample <= Cycles || _nextSample - Cycles > 1000
                || Rtc.CycleRemainder >= TimebaseHz || !Bus.ValidSessionBanks()
                || !ValidClockState() || (Waiting && Sleeping)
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
            Audio.Clear();
            Video.Reset();
            return true;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or ArgumentException or OverflowException)
        {
            using var rollback = new SessionArchive(backup);
            ArchiveState(rollback, backupVersion);
            ArchiveMicrophoneConversions(rollback);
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

    private void ArchiveState(SessionArchive archive, uint version)
    {
        if (version >= 4)
        {
            ArchiveMotion(archive);
        }
        else
        {
            DisconnectMotionSensor();
        }
        if (version >= 3)
        {
            int width = archive.I32(PixelWidth);
            int height = archive.I32(PixelHeight);
            bool externalLcd = archive.Boolean(UsesExternalLcd);
            // Keeps the configured bus width; version 7 restores the saved one below.
            ConfigureDisplay(width, height, externalLcd, LcdBusWidth == 8 ? 8 : 16);
        }
        else if (PixelWidth != 128 || PixelHeight != 128 || _lcd is not null)
        {
            ConfigureDisplay(128, 128);
        }
        if (_sound is not SpgSoundProcessor sound)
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
        state.Argument0 = archive.U32(state.Argument0);
        state.Argument1 = archive.U32(state.Argument1);
        state.JumpDestination = archive.U32(state.JumpDestination);
        state.CycleBudget = archive.I32(state.CycleBudget);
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
        archive.Values(_dmaLatched);
        _rng = archive.U32(_rng);
        Bus.ArchiveVideoStorage(archive);
        sound.Archive(archive);
        if (version >= 2)
        {
            state.IrqShiftBuffer = archive.U32(state.IrqShiftBuffer);
            state.FiqShiftBuffer = archive.U32(state.FiqShiftBuffer);
        }
        if (version >= 3)
        {
            _lcd?.Archive(archive);
        }
        if (version >= 5)
        {
            ArchivePipeline(archive, ref state);
            _cpuClockRemainder = archive.U64(_cpuClockRemainder);
            _cpuClockDenominator = archive.U64(_cpuClockDenominator);
        }
        else
        {
            Cpu.ClearPipeline();
            _cpuClockRemainder = 0;
            _cpuClockDenominator = CpuClockHz;
            // Legacy phases were elapsed 48 MHz master ticks; retain the
            // accumulated counter position while converting their units.
            for (int timer = 0; timer < _timerPhases.Length; timer++)
            {
                ushort control = _memory[TimerBase(timer)];
                ulong frequency = (control & 15) is 0 or 1 ? TimebaseHz : TimerSourceHz(control, SystemClockHz);
                _timerPhases[timer] = checked(_timerPhases[timer] * frequency);
            }
            for (int timer = 0; timer < _timebasePhases.Length; timer++)
            {
                int which = timer * 4 + (_memory[0x78b0 + timer] & 3);
                if (which != 0)
                {
                    _timebasePhases[timer] = checked(_timebasePhases[timer] * (1UL << (which - 1)));
                }
            }
        }
        Waiting = version >= 6 && archive.Boolean(Waiting);
        if (version >= 7)
        {
            _lcd?.ArchiveBus(archive);
        }
        else
        {
            _lcd?.ResetBus();
        }
        if (version >= 9)
        {
            ArchiveRemovableFlash(archive);
        }
        else if (archive.Reading)
        {
            EjectRemovableFlash();
        }
    }
}
