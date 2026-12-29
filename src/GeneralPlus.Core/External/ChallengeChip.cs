// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.External;

/// <summary>
/// A small chip beside the ROM that firmware questions to recognise its own board. It
/// shares one data line with the CPU, which clocks it and selects what a clock does with
/// two mode lines. The CPU shifts in a byte, selects one of two answers, has it
/// computed and loaded, and shifts it out, highest bit first.
/// </summary>
/// <remarks>
/// Worked out from firmware's questions and its table of expected answers; the part is unknown.
/// One firmware leaves its data pin an output while it reads an answer, and before one
/// question loads several times instead of sending a byte, then expects the answer for
/// zero. Both work only if the chip's level wins and loading leaves no answer behind.
/// </remarks>
public sealed class ChallengeChip
{
    private const int Shift = 0;
    private const int SelectMask = 1;
    private const int SelectSequence = 2;
    private const int Load = 3;
    private const byte Mask = 0x5a;

    private byte _shifter;
    private byte _answer;
    private int _selected;
    private bool _answered;
    private bool _clock;

    /// <summary>Whether the chip drives the data line: from the loading of an answer to the next load.</summary>
    public bool Drives { get; private set; }

    /// <summary>The level the chip gives the data line while it drives it.</summary>
    public bool Output => (_shifter & 0x80) != 0;

    /// <summary>Returns to the state after power-up.</summary>
    public void Reset()
    {
        _shifter = 0;
        _answer = 0;
        _selected = Shift;
        _answered = false;
        _clock = false;
        Drives = false;
    }

    /// <summary>Takes the levels of the lines; a rising clock acts.</summary>
    /// <param name="clock">The clock line.</param>
    /// <param name="mode">The two mode lines, 0 to 3.</param>
    /// <param name="data">The data line, when the CPU drives it.</param>
    public void Update(bool clock, int mode, bool data)
    {
        bool rising = clock && !_clock;
        _clock = clock;
        if (!rising)
        {
            return;
        }
        switch (mode)
        {
            case SelectMask or SelectSequence:
                _selected = mode;
                break;
            case Load:
                _shifter = _answer;
                _answer = 0;
                Drives = _answered;
                _answered = false;
                break;
            case Shift when _selected != Shift:
                _answer = _selected == SelectMask ? (byte)(_shifter ^ Mask) : Next(_shifter);
                _selected = Shift;
                _answered = true;
                break;
            default:
                _shifter = (byte)((_shifter << 1) | (data ? 1 : 0));
                break;
        }
    }

    /// <summary>The value after this one in the sequence of an 8-bit shift register with inverted feedback.</summary>
    internal static byte Next(byte value)
    {
        if (value == 0xff)
        {
            return 0xfe; // The one value the feedback would not leave.
        }
        int feedback = ~((value >> 7) ^ (value >> 3) ^ (value >> 2) ^ (value >> 1)) & 1;
        return (byte)((value << 1) | feedback);
    }

    internal void Archive(SessionArchive archive)
    {
        _shifter = (byte)archive.I32(_shifter);
        _answer = (byte)archive.I32(_answer);
        _selected = archive.I32(_selected) & 3;
        _answered = archive.Boolean(_answered);
        _clock = archive.Boolean(_clock);
        Drives = archive.Boolean(Drives);
    }
}
