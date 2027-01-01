// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl162;

namespace GeneralPlus.InternalRomCheck;

/// <summary>Collects the notes and voice samples the ROM, or its replacement, gives the sound channels.</summary>
internal sealed class SoundRecorder
{
    private const int NoteChannels = 13;
    private const int Channels = 16;
    private const uint EnabledChannels = 0x7b80;
    private const uint FirstChannel = 0x7c00;
    private const uint LastChannel = FirstChannel + (Channels * 16) - 1;
    private const uint FirstPhase = 0x7e00;
    private const uint WaveData = 11;

    private readonly Gpl162xx _chip;
    private bool _reading;
    private readonly bool[] _prepared = new bool[NoteChannels];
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
            RecordNotes(value);
        }
    }

    private void RecordVoice(int voice, uint register, ushort value)
    {
        if (register == 0)
        {
            var started = new Voice(Frame, []);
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
            Notes.Add(new Note(Frame, channel, _chip.Peek(registers), _chip.Peek(registers + 1), _chip.Peek(registers + 2),
                _chip.Peek(registers + 3), ((uint)_chip.Peek(phases) << 16) | _chip.Peek(phases + 4)));
        }
        _reading = false;
    }
}
