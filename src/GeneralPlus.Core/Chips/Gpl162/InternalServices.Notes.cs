// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Chips.Gpl162;

// How a note becomes sound: the program's instruments hold the wave, its envelope and its pitch.
internal sealed partial class InternalServices
{
    private const uint EnabledChannels = 0x7b80;
    private const uint BeatBase = 0x7b84;
    private const uint BeatCount = 0x7b85;
    private const uint ReleasedChannels = 0x7b8a;
    private const uint StoppedChannels = 0x7b8b;
    private const uint PlayingChannels = 0x7b8f;
    private const uint ManualEnvelopes = 0x7b95;
    private const uint FirstChannel = 0x7c00;
    private const uint FirstPhase = 0x7e00;
    private const uint ChannelSize = 16;

    // Registers of a channel.
    private const uint StartAddress = 0;
    private const uint Mode = 1;
    private const uint LoopAddress = 2;
    private const uint PanVolume = 3;
    private const uint FirstEnvelope = 4;
    private const uint EnvelopeLevel = 5;
    private const uint SecondEnvelope = 6;
    private const uint EnvelopeBank = 7;
    private const uint EnvelopeAddress = 8;
    private const uint PreviousWaveData = 9;
    private const uint LoopEnvelope = 10;
    private const uint WaveData = 11;
    private const uint AdpcmSelect = 13;
    // And of its phase.
    private const uint PhaseHigh = 0;
    private const uint PhaseLow = 4;
    private const ushort Silence = 0x8000;

    private const ushort SixteenBit = 0x4000;
    private const ushort Adpcm = 0x8000;
    private const ushort LoopWave = 0x2000;
    private const ushort LoopAdpcm = 0x3000;
    private const ushort Adpcm36 = 0xbe00;

    // Words of an instrument, whose wave follows.
    private const uint InstrumentRate = 8;
    private const uint InstrumentLoop = 12;
    private const uint InstrumentEnvelope = 14;
    private const uint InstrumentFlags = 16;
    private const uint InstrumentRelease = 18;
    private const uint InstrumentMix = 19;
    private const uint InstrumentSize = 20;
    private const int IsSixteenBit = 0x10;
    private const int IsAdpcm = 0x40;
    private const int IsAdpcm36 = 0x80;

    private readonly int[] _noteVelocities = new int[NoteChannels];
    // The instrument's own pan and volume.
    private readonly ushort[] _noteMixes = new ushort[NoteChannels];

    private static uint ChannelRegisters(int channel) => FirstChannel + ((uint)channel * ChannelSize);

    private void StartNote(int channel, int part, int note)
    {
        uint instrument = FindInstrument(part, note);
        int flags = _machine.Peek(instrument + InstrumentFlags);
        uint wave = (instrument + InstrumentSize) & 0x3fffff;
        uint loop = instrument + ReadLong(instrument + InstrumentLoop);
        uint envelope = instrument + ReadLong(instrument + InstrumentEnvelope);
        int mode = (flags & IsSixteenBit) != 0 ? SixteenBit : 0;
        ushort first = (flags & IsSixteenBit) != 0 ? Silence : (ushort)0x8080;
        ushort adpcm = 0;
        if ((flags & IsAdpcm) == 0)
        {
            mode |= LoopWave;
        }
        else if ((flags & IsAdpcm36) != 0)
        {
            mode |= Adpcm | LoopAdpcm;
            first = Silence;
            adpcm = Adpcm36;
        }
        else
        {
            // Its first word is the first sample.
            mode |= Adpcm | LoopWave;
            first = _machine.Peek(wave++);
        }
        mode |= (int)((wave >> 16) | (((loop >> 16) & 0x3f) << 6));
        ushort release = _machine.Peek(instrument + InstrumentRelease);
        _noteMixes[channel] = _machine.Peek(instrument + InstrumentMix);

        uint registers = ChannelRegisters(channel);
        _machine.Write(ManualEnvelopes, (ushort)(_machine.Read(ManualEnvelopes) & ~(1 << channel)));
        _machine.Write(registers + StartAddress, (ushort)wave);
        _machine.Write(registers + AdpcmSelect, adpcm);
        _machine.Write(registers + Mode, (ushort)mode);
        _machine.Write(registers + LoopAddress, (ushort)loop);
        _machine.Write(registers + PanVolume, MixNote(channel));
        _machine.Write(registers + EnvelopeBank, (ushort)(envelope >> 16));
        _machine.Write(registers + EnvelopeAddress, (ushort)envelope);
        _machine.Write(registers + FirstEnvelope, _machine.Peek(envelope));
        _machine.Write(registers + SecondEnvelope, _machine.Peek(envelope + 1));
        _machine.Write(registers + EnvelopeLevel, 0);
        _machine.Write(registers + LoopEnvelope, (ushort)((release & 0xff00) << 1));
        _machine.Write(registers + PreviousWaveData, first);
        _machine.Write(registers + WaveData, first);

        uint phase = NotePhase(_machine.Peek(instrument + InstrumentRate), note - (flags >> 8));
        uint phases = FirstPhase + ((uint)channel * ChannelSize);
        _machine.Write(phases + PhaseHigh, (ushort)(phase >> 16));
        _machine.Write(phases + PhaseLow, (ushort)phase);
        foreach (uint register in (ReadOnlySpan<uint>)[1, 2, 5, 6, 7])
        {
            _machine.Write(phases + register, 0);
        }
        _machine.Write(phases + 3, (ushort)(release & 0xff));
    }

    /// <summary>The instrument of a part's program for the range of keys a note is in.</summary>
    private uint FindInstrument(int part, int note)
    {
        int program = _machine.Peek(PartFixedProgram + (uint)part);
        if (program >= 128)
        {
            program = _machine.Peek(PartProgram + (uint)part);
        }
        uint keys = _machine.Peek(ProgramKeys) + (uint)program;
        uint range = _machine.Peek(keys);
        uint end = _machine.Peek(keys + 1);
        while (range + 1 < end && note > (_machine.Peek(_machine.Peek(KeyRanges) + range) & 0xff))
        {
            range++;
        }
        uint entry = _machine.Peek(Instruments) + (2 * range);
        return ((uint)(_machine.Peek(entry) & 0x3f) << 16) | _machine.Peek(entry + 1);
    }

    /// <summary>The step through a wave recorded at a rate that plays it some keys higher or lower.</summary>
    private uint NotePhase(ushort rate, int keys)
    {
        // Ratios below the recorded key are 16 times as precise.
        uint ratio = _machine.Peek((uint)(_machine.Peek(PitchRatios) + keys));
        return ((rate * ratio) >> (keys < 0 ? 12 : 8)) & 0x7ffff;
    }

    /// <summary>A channel's pan and volume: those of its note, its instrument, its part and the song.</summary>
    private ushort MixNote(int channel)
    {
        uint part = (uint)_noteParts[channel];
        int ownPan = _noteMixes[channel] & 0xff;
        int partPan = _machine.Peek(PartPan + part);
        int pan = partPan <= MiddlePan ? (partPan * ownPan) >> 6 : FullVolume - (((FullVolume - partPan) * (FullVolume - ownPan)) >> 6);
        int volume = _machine.Peek(PartExpression + part);
        foreach (int factor in (ReadOnlySpan<int>)[_machine.Peek(PartVolume + part), _machine.Peek(PartMix + part), _noteVelocities[channel],
            _noteMixes[channel] >> 8, _machine.Peek(SongVolume)])
        {
            volume = (volume * factor) >> 7;
        }
        return (ushort)((Math.Clamp(pan, 0, FullVolume) << 8) | (volume & 0xff));
    }

    /// <summary>Lets the channels set up since the last delay start together.</summary>
    private void StartNotes()
    {
        _machine.Write(StoppedChannels, (ushort)_startingChannels);
        _machine.Write(EnabledChannels, (ushort)(_machine.Read(PlayingChannels) | _startingChannels));
        _startingChannels = 0;
    }

    private int StopChannel(int channel)
    {
        channel &= 15;
        if (channel < NoteChannels)
        {
            _noteParts[channel] = Free;
            _noteBeats[channel] = 0;
            _startingChannels &= ~(1 << channel);
        }
        ushort bit = (ushort)(1 << channel);
        ushort playing = _machine.Read(PlayingChannels);
        if ((playing & bit) == 0)
        {
            return 0;
        }
        uint registers = ChannelRegisters(channel);
        int cycles = EnvelopeStepCycles * (_machine.Read(registers + EnvelopeLevel) & FullEnvelope);
        _machine.Write(ReleasedChannels, (ushort)(_machine.Read(ReleasedChannels) | bit));
        _machine.Write(registers + FirstEnvelope, 0);
        _machine.Write(registers + EnvelopeLevel, 0);
        _machine.Write(registers + SecondEnvelope, 0);
        _machine.Write(registers + WaveData, Silence);
        _machine.Write(EnabledChannels, (ushort)(playing & ~bit));
        return cycles;
    }
}
