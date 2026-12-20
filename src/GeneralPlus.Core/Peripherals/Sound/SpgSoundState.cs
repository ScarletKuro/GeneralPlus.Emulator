// SPDX-License-Identifier: BSD-3-Clause
// State adapted from src/audio.hpp. Copyright Ryan Holtz, Jonathan Gevaryahu.

namespace GeneralPlus.Core.Peripherals.Sound;

/// <summary>A detached diagnostic snapshot, not a persistent save-state format.</summary>
public sealed record SpgSoundState(
    ushort[] VoiceRegisters,
    ushort[] PhaseRegisters,
    ushort[] ControlRegisters,
    byte[] SampleShifts,
    uint[] SampleCounts,
    double[] ChannelRates,
    double[] RateAccumulators,
    uint[] RampdownFrames,
    uint[] EnvelopeFrames,
    uint[] EnvelopeAddresses,
    ushort BeatBaseCount,
    double OutputPhase,
    short LeftSample,
    short RightSample,
    SoundTimerState BeatTimer,
    SoundTimerState[] ChannelTimers,
    ImaSoundState[] ImaDecoders,
    Adpcm36SoundState[] Adpcm36Decoders);
