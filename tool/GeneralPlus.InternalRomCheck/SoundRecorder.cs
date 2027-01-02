// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl162;

namespace GeneralPlus.InternalRomCheck;

/// <summary>Collects the notes and voice samples the ROM, or its replacement, gives the sound channels.</summary>
internal sealed class SoundRecorder
{
    private const int NoteChannels = 13;
    private const int Channels = 16;
    private const uint EnabledChannels = 0x7b80;
    private const uint ReleasedChannels = 0x7b8a;
    // The ROM turns the envelope down, which takes up to 0.35 ms, before it switches a channel off.
    private const ulong LongestStop = 96_000;
    private const uint FirstChannel = 0x7c00;
    private const uint LastChannel = FirstChannel + (Channels * 16) - 1;
    private const uint FirstPhase = 0x7e00;
    private const uint WaveData = 11;
    // Where the ROM tells the program which voices have ended, a bit for each.
    private const uint FinishedVoices = 0x01a0;

    private readonly Gpl162xx _chip;
    private bool _reading;
    private readonly bool[] _prepared = new bool[NoteChannels];
    // For each channel whose note sounds, its place in the list and when it started.
    private readonly (int Index, ulong Start)?[] _sounding = new (int, ulong)?[NoteChannels];
    // For each channel, its last note that was released, and when.
    private readonly (int Index, ulong Time)?[] _released = new (int, ulong)?[NoteChannels];
    private readonly Voice?[] _playing = new Voice?[Channels - NoteChannels];

    public SoundRecorder(Gpl162xx chip)
    {
        _chip = chip;
        chip.RegisterAccessed = OnAccess;
    }

    public int Frame { get; set; }

    public List<Note> Notes { get; } = [];

    /// <summary>The recorded voices, in the order they start.</summary>
    public List<Voice> Voices { get; } = [];

    private void OnAccess(uint address, ushort value, bool write)
    {
        if (!write || _reading)
        {
            return;
        }
        if (address is >= FirstChannel and <= LastChannel)
        {
            int channel = (int)(address - FirstChannel) / 16;
            uint register = (address - FirstChannel) % 16;
            if (channel >= NoteChannels)
            {
                RecordVoice(channel - NoteChannels, register, value);
            }
            else if (register == 0)
            {
                _prepared[channel] = true;
            }
        }
        else if (address == EnabledChannels)
        {
            NoteFinishedVoices();
            CutNotes(~value);
            RecordNotes(value);
        }
        else if (address == ReleasedChannels)
        {
            EndNotes(value, NoteEnd.Released);
        }
    }

    /// <summary>Notes which voices have ended; also called after every frame.</summary>
    public void NoteFinishedVoices()
    {
        ushort finished = _chip.Peek(FinishedVoices);
        for (int voice = 0; voice < _playing.Length; voice++)
        {
            if ((finished & (1 << voice)) != 0 && _playing[voice] is { } ended)
            {
                ended.Finished = true;
            }
        }
    }

    /// <summary>Gives the notes that still sound the length they have at the end of the recording.</summary>
    public void Finish() => EndNotes(channels: -1, NoteEnd.Recording);

    private void CutNotes(int channels)
    {
        EndNotes(channels, NoteEnd.Cut);
        for (int channel = 0; channel < NoteChannels; channel++)
        {
            if ((channels & (1 << channel)) != 0 && _released[channel] is (int index, ulong time) && _chip.Cycles - time <= LongestStop)
            {
                Notes[index] = Notes[index] with { End = NoteEnd.Cut };
            }
        }
    }

    private void EndNotes(int channels, NoteEnd end)
    {
        for (int channel = 0; channel < NoteChannels; channel++)
        {
            if ((channels & (1 << channel)) != 0 && _sounding[channel] is (int index, ulong start))
            {
                Notes[index] = Notes[index] with { Length = _chip.Cycles - start, End = end };
                _sounding[channel] = null;
                _released[channel] = end == NoteEnd.Released ? (index, _chip.Cycles) : null;
            }
        }
    }

    private void RecordVoice(int voice, uint register, ushort value)
    {
        if (register == 0)
        {
            var started = new Voice(Frame);
            _playing[voice] = started;
            Voices.Add(started);
        }
        else if (register == WaveData)
        {
            _playing[voice]?.Samples.Add(value);
        }
    }

    private void RecordNotes(ushort enabled)
    {
        // Reading a register is an access too.
        _reading = true;
        for (int channel = 0; channel < NoteChannels; channel++)
        {
            if (!_prepared[channel] || (enabled & (1 << channel)) == 0)
            {
                continue;
            }
            _prepared[channel] = false;
            uint registers = FirstChannel + ((uint)channel * 16);
            uint phases = FirstPhase + ((uint)channel * 16);
            EndNotes(1 << channel, NoteEnd.Cut);
            _released[channel] = null;
            _sounding[channel] = (Notes.Count, _chip.Cycles);
            Notes.Add(new Note(Frame, channel, _chip.Peek(registers), _chip.Peek(registers + 1), _chip.Peek(registers + 2),
                _chip.Peek(registers + 3), ((uint)_chip.Peek(phases) << 16) | _chip.Peek(phases + 4)));
        }
        _reading = false;
    }
}
