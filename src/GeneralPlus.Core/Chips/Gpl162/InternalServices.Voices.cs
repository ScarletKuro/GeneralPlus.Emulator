// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl162;

// Recorded sounds. A timer per voice asks for the next sample with a fast interrupt, which
// puts it into the wave data of a sound channel that plays what the CPU writes.
internal sealed partial class InternalServices
{
    private const int VoiceCount = 3;
    private const int FirstVoiceChannel = 13;
    private const uint VoiceTimers = 0x78c0;
    private const uint FinishedVoices = 0x01a0;
    private const uint SelectedVoice = 0x08d3;
    private const uint VoiceAddresses = 0x08d4;
    private const uint PlayedPieces = 0x08dd;
    private const ushort VoiceMode = 0x4000;
    private const ushort VoicePanVolume = 0x407f;
    private const ushort FullEnvelope = 0x007f;
    private const ushort VoiceLoopEnvelope = 0xfe00;

    // The ROM decodes this many samples at a time, two pieces ahead of the one that plays, and
    // ends the voice once it has decoded the last one: the last two pieces are never heard.
    private const int VoicePiece = 88;
    private const int UnplayedPieces = 2;

    private readonly AdpcmWave[] _voices = new AdpcmWave[VoiceCount];
    private readonly int[] _voiceSamples = new int[VoiceCount];

    private int Voice => Math.Min((int)_machine.Peek(SelectedVoice), VoiceCount - 1);

    private void OpenVoice()
    {
        int voice = Voice;
        AdpcmWave wave = _voices[voice];
        wave.Start(2L * ReadLong(VoiceAddresses + (2 * (uint)voice)));
        int pieces = (wave.CountSamples() + VoicePiece - 1) / VoicePiece;
        _voiceSamples[voice] = Math.Max(pieces - UnplayedPieces, 0) * VoicePiece;
    }

    /// <summary>Takes the time of decoding, when a piece of the selected voice has been played since.</summary>
    private bool DecodeVoice()
    {
        uint piecePlayed = PlayedPieces + (uint)Voice;
        if (_machine.Peek(piecePlayed) == 0)
        {
            WorkFor(0);
            return false;
        }
        _machine.Write(piecePlayed, 0);
        WorkFor(DecodePieceCycles + TransferCycles(DecodePieceBytes));
        return true;
    }

    /// <summary>Sets up the channel of the voice the program selected.</summary>
    /// <returns>The cycles it takes to stop what the channel played.</returns>
    private int PlayVoice()
    {
        int voice = Voice;
        int channel = FirstVoiceChannel + voice;
        int cycles = StopChannel(channel);
        ushort bit = (ushort)(1 << channel);
        uint registers = ChannelRegisters(channel);
        _machine.Write(ManualEnvelopes, (ushort)(_machine.Read(ManualEnvelopes) | bit));
        _machine.Write(FinishedVoices, (ushort)(_machine.Peek(FinishedVoices) & ~(1 << voice)));
        _machine.Write(registers + StartAddress, 0);
        _machine.Write(registers + LoopAddress, 0);
        _machine.Write(registers + Mode, VoiceMode);
        _machine.Write(registers + PanVolume, VoicePanVolume);
        _machine.Write(registers + FirstEnvelope, 0);
        _machine.Write(registers + SecondEnvelope, 0);
        _machine.Write(registers + EnvelopeBank, 0);
        _machine.Write(registers + EnvelopeAddress, 0);
        _machine.Write(registers + EnvelopeLevel, FullEnvelope);
        _machine.Write(registers + LoopEnvelope, VoiceLoopEnvelope);
        _machine.Write(registers + WaveData, Silence);
        _machine.Write(StoppedChannels, bit);
        _machine.Write(EnabledChannels, (ushort)(_machine.Read(PlayingChannels) | bit));
        return cycles;
    }

    private void PlayVoices()
    {
        Charge(FastInterruptCycles);
        for (int voice = VoiceCount - 1; voice >= 0; voice--)
        {
            uint timer = VoiceTimers + (8 * (uint)voice);
            ushort control = _machine.Read(timer);
            if ((control & TopBit) == 0)
            {
                continue;
            }
            _machine.Write(timer, control);
            int channel = FirstVoiceChannel + voice;
            if (_voiceSamples[voice] == 0)
            {
                _machine.Write(FinishedVoices, (ushort)(_machine.Peek(FinishedVoices) | (1 << voice)));
                _machine.Write(timer, 0);
                Charge(StopChannel(channel));
                continue;
            }
            ushort sample = (ushort)(_voices[voice].Next() ^ TopBit);
            _voiceSamples[voice]--;
            if (_voiceSamples[voice] % VoicePiece == 0)
            {
                _machine.Write(PlayedPieces + (uint)voice, 1);
            }
            Charge(VoiceSampleCycles);
            uint registers = ChannelRegisters(channel);
            _machine.Write(registers + PreviousWaveData, sample);
            _machine.Write(registers + WaveData, sample);
        }
    }

    private void ArchiveVoices(SessionArchive archive)
    {
        for (int voice = 0; voice < VoiceCount; voice++)
        {
            _voices[voice].Archive(archive);
            _voiceSamples[voice] = archive.I32(_voiceSamples[voice]);
            if (_voiceSamples[voice] < 0)
            {
                throw new InvalidDataException("Invalid voice length.");
            }
        }
    }
}
