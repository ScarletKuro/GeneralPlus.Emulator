// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl162;

// Songs: a list of events in the flash, which play notes on the sound channels. The program
// keeps its instruments in RAM and answers when a song ends and for the drums.
internal sealed partial class InternalServices
{
    private const int NoteChannels = 13;
    private const int DrumPart = 9;
    private const int Free = -1;

    // What the program and the ROM keep for each of the 16 parts of a song.
    private const int PartCount = 16;
    private const uint PartPan = 0x0033;
    private const uint PartVolume = 0x0044;
    private const uint PartMix = 0x0055;
    private const uint PartFixedProgram = 0x0066;
    private const uint PartExpression = 0x0076;
    private const uint PartProgram = 0x0113;
    private const ushort MiddlePan = 0x0040;
    private const ushort FullVolume = 0x007f;

    private const uint UsableChannels = 0x0032;
    private const uint SongState = 0x00ed;
    private const ushort SongEnded = 1;
    private const ushort SongPlaying = 3;
    private const uint SongVolume = 0x0111;
    private const uint AudibleParts = 0x0177;
    private const uint ProgramKeys = 0x0199;
    private const uint KeyRanges = 0x019a;
    private const uint Instruments = 0x019b;
    private const uint PitchRatios = 0x019c;
    private const uint BeatLength = 0x019e;
    private const uint SongAddress = 0x02a1;
    private const uint DrumRequests = 0x08d2;
    private const int NoDrum = 15;

    private const ushort BeatInterrupt = 0x8000;
    private const ushort BeatElapsed = 0x4000;

    // Notes sounding, and beats until each ends, by sound channel.
    private readonly int[] _noteParts = new int[NoteChannels];
    private readonly int[] _noteBeats = new int[NoteChannels];
    private readonly uint[] _noteOrder = new uint[NoteChannels];
    private uint _notesPlayed;
    private uint _songPosition;
    private int _songDelay;
    private int _startingChannels;

    private void ResetSound()
    {
        foreach (AdpcmWave voice in _voices)
        {
            voice.Stop();
        }
        Array.Clear(_voiceSamples);
        Array.Fill(_noteParts, Free);
        Array.Clear(_noteBeats);
        Array.Clear(_noteOrder);
        _startingChannels = 0;
        Array.Clear(_noteVelocities);
        Array.Clear(_noteMixes);
        _notesPlayed = 0;
        _songPosition = 0;
        _songDelay = 0;
    }

    private void StartSong()
    {
        _songPosition = ReadLong(SongAddress);
        SkipToNextEvent();
        ResetControllers();
        _machine.Write(SongState, SongPlaying);
        _machine.Write(BeatBase, _machine.Peek(BeatLength));
        _machine.Write(BeatCount, BeatInterrupt | BeatElapsed);
    }

    /// <summary>
    /// Leaves one beat until what the last song had next, the end of a note or its own next events,
    /// and takes what that skips from everything after it: the ROM counts to one event at a time.
    /// </summary>
    private void SkipToNextEvent()
    {
        int skipped = _noteBeats.Append(_songDelay).Where(beats => beats > 0).DefaultIfEmpty(1).Min() - 1;
        for (int channel = 0; channel < NoteChannels; channel++)
        {
            _noteBeats[channel] = Math.Max(_noteBeats[channel] - skipped, 0);
        }
        _songDelay = Math.Max(_songDelay - skipped, 1);
    }

    private void ResetControllers()
    {
        for (uint part = 0; part < PartCount; part++)
        {
            _machine.Write(PartPan + part, MiddlePan);
            _machine.Write(PartVolume + part, FullVolume);
            _machine.Write(PartExpression + part, FullVolume);
        }
        // Notes still sounding belong to no part from here on, but end when they would have.
        Array.Fill(_noteParts, Free);
    }

    /// <summary>Plays on after a beat.</summary>
    private void PlaySong()
    {
        if ((_machine.Peek(SongState) & 2) == 0 || (_machine.Read(BeatCount) & BeatElapsed) == 0)
        {
            return;
        }
        _machine.Write(BeatCount, 0);
        _machine.Write(BeatCount, BeatInterrupt | BeatElapsed | 1);
        for (int channel = 0; channel < NoteChannels; channel++)
        {
            if (_noteBeats[channel] != 0 && --_noteBeats[channel] == 0)
            {
                _noteParts[channel] = Free;
                _machine.Write(ReleasedChannels, (ushort)(_machine.Read(ReleasedChannels) | (1 << channel)));
            }
        }
        if (_songDelay > 0)
        {
            _songDelay--;
        }
        if (_songDelay == 0)
        {
            PlayEvents();
        }
    }

    /// <summary>Plays the events up to the next delay.</summary>
    private void PlayEvents()
    {
        while (true)
        {
            ushort word = NextSongWord();
            switch (word >> 12)
            {
                case 0:
                    ushort note = NextSongWord();
                    PlayNote(word & 15, (note >> 8) & 127, note & 127, NextSongWord());
                    break;
                case 1:
                    _songDelay = word & 0x7ff;
                    if ((word & 0x800) != 0)
                    {
                        _songDelay |= (NextSongWord() & 7) << 11;
                    }
                    StartNotes();
                    return;
                case 2:
                    NextSongWord();
                    break;
                case 3:
                    SetController((uint)((word >> 8) & 15), word & 127, NextSongWord() & 127);
                    break;
                case 4:
                    _machine.Write(PartProgram + (uint)((word >> 8) & 15), (ushort)(word & 127));
                    break;
                case 5:
                    // The tempo it was written for; the delays are in beats of the same length.
                    break;
                case 7 or 8:
                    _songPosition += 1 + (uint)(word & 127);
                    break;
                default:
                    EndSong();
                    return;
            }
        }
    }

    private ushort NextSongWord() => ReadFlashWord(_songPosition++);

    private void EndSong()
    {
        ResetControllers();
        _machine.Write(SongState, SongEnded);
        for (int channel = 0; channel < NoteChannels; channel++)
        {
            if ((_machine.Peek(UsableChannels) & (1 << channel)) != 0)
            {
                StopChannel(channel);
            }
        }
        _machine.Write(BeatCount, BeatElapsed);
    }

    private void SetController(uint part, int controller, int value)
    {
        uint? setting = controller switch
        {
            7 => PartVolume,
            10 => PartPan,
            11 => PartExpression,
            _ => null
        };
        if (setting is not uint address)
        {
            return;
        }
        _machine.Write(address + part, (ushort)value);
        for (int channel = 0; channel < NoteChannels; channel++)
        {
            if (_noteParts[channel] == part)
            {
                _machine.Write(ChannelRegisters(channel) + PanVolume, MixNote(channel));
            }
        }
    }

    private void PlayNote(int part, int note, int velocity, ushort beats)
    {
        if (beats == 0 || (_machine.Peek(AudibleParts) & (1 << part)) == 0)
        {
            return;
        }
        if (part == DrumPart)
        {
            RequestDrum(note);
            return;
        }
        if (FindChannel(part) is not int channel)
        {
            return;
        }
        _noteParts[channel] = part;
        _noteBeats[channel] = beats;
        _noteOrder[channel] = ++_notesPlayed;
        _noteVelocities[channel] = velocity;
        StartNote(channel, part, note);
        _startingChannels |= 1 << channel;
    }

    /// <summary>Asks the program to play a recorded drum: it has room for three at once, a digit each.</summary>
    private void RequestDrum(int drum)
    {
        int requests = _machine.Peek(DrumRequests);
        int shift = (requests & 15) == NoDrum ? 0 : ((requests >> 4) & 15) == NoDrum ? 4 : 8;
        _machine.Write(DrumRequests, (ushort)((requests & ~(15 << shift)) | (drum << shift)));
    }

    /// <summary>A silent channel, or the one with the oldest note, of the same part if it has any.</summary>
    private int? FindChannel(int part)
    {
        int usable = _machine.Peek(UsableChannels) & ((1 << NoteChannels) - 1);
        int busy = _machine.Read(PlayingChannels) | _startingChannels;
        int? oldest = null;
        for (int channel = 0; channel < NoteChannels; channel++)
        {
            if ((usable & (1 << channel)) == 0)
            {
                continue;
            }
            if ((busy & (1 << channel)) == 0)
            {
                return channel;
            }
            if (oldest is not int other || Precedence(channel).CompareTo(Precedence(other)) < 0)
            {
                oldest = channel;
            }
        }
        if (oldest is int taken)
        {
            StopChannel(taken);
        }
        return oldest;

        (bool, bool, uint) Precedence(int channel) => (_noteParts[channel] != Free, _noteParts[channel] != part, _noteOrder[channel]);
    }

    private void ArchiveSong(SessionArchive archive)
    {
        for (int channel = 0; channel < NoteChannels; channel++)
        {
            _noteParts[channel] = archive.I32(_noteParts[channel]);
            _noteBeats[channel] = archive.I32(_noteBeats[channel]);
            _noteVelocities[channel] = archive.I32(_noteVelocities[channel]);
        }
        archive.Values(_noteOrder);
        archive.Values(_noteMixes);
        _notesPlayed = archive.U32(_notesPlayed);
        _songPosition = archive.U32(_songPosition);
        _songDelay = archive.I32(_songDelay);
        _startingChannels = archive.I32(_startingChannels);
        if (_noteParts.Any(part => part is < Free or >= PartCount) || _noteBeats.Any(beats => beats < 0) || _songDelay < 0)
        {
            throw new InvalidDataException("Invalid song state.");
        }
    }
}
