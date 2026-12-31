// SPDX-License-Identifier: GPL-2.0-or-later
using System.Numerics;
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

/// <summary>
/// Sends a wireless handle's word while a key is held, and for a moment after anything changes.
/// </summary>
/// <remarks>
/// The timing is inside the windows the receiving firmware accepts; how often a real handle repeats
/// its word was not measured. The firmware takes a word that arrives three times in a row, so each
/// is sent a little longer than that, which also carries a short tap.
/// </remarks>
/// <param name="profile">The receiver's pin.</param>
public sealed class WirelessInput(WirelessHandleProfile profile)
{
    private const int CheckBits = 3;
    private const int CodeBits = WirelessHandleProfile.WordBits + CheckBits;
    private const int Repeats = 5;
    // Each bit is a mark and a gap, which is twice as long for a zero.
    private const ulong MarksPerSecond = 3200;
    private const ulong WordsPerSecond = 50;
    private int _keys;
    private int _accessory;
    private int _tapped;
    private int _word;
    private int _remaining;
    private int _edge;
    private ulong _wordStart;
    private ulong _nextEdge;

    /// <summary>Whether the handle is transmitting.</summary>
    public bool Moving { get; private set; }

    /// <summary>Machine time before which sampling changes nothing the machine can observe.</summary>
    internal ulong NextChange => Moving ? _nextEdge : ulong.MaxValue;

    /// <summary>Presses or releases an input's keys on the handle.</summary>
    public void Press(IEnumerable<InputSignal> signals, bool down)
    {
        int bits = 0;
        foreach (InputSignal signal in signals)
        {
            bits |= signal.Type == InputSignal.Wireless ? 1 << signal.Bit!.Value : 0;
        }
        int keys = down ? _keys | bits : _keys & ~bits;
        if (keys == _keys)
        {
            return;
        }
        _keys = keys;
        _tapped |= down ? bits : 0;
        Transmit();
    }

    /// <summary>Attaches the accessory that closes these contacts in the handle.</summary>
    /// <param name="bits">The bits the accessory sets in the word; 0 for none.</param>
    public void Attach(int bits)
    {
        if (bits != _accessory)
        {
            _accessory = bits;
            Transmit();
        }
    }

    /// <summary>Drives the receiver's pin for the machine time of one input tick.</summary>
    public void Sample(IInputPins machine, ulong ticksPerSecond, ulong cycles)
    {
        while (Moving && cycles >= _nextEdge)
        {
            if (_edge == 0)
            {
                StartWord(cycles);
            }
            bool mark = _edge % 2 == 0;
            profile.Receiver.Apply(machine, mark);
            ulong unit = ticksPerSecond / MarksPerSecond;
            int bit = _edge / 2;
            _edge++;
            if (mark)
            {
                _nextEdge = cycles + unit;
            }
            else if (bit < CodeBits)
            {
                _nextEdge = cycles + (((Code(_word) >> (CodeBits - 1 - bit)) & 1) != 0 ? unit : 2 * unit);
            }
            else
            {
                FinishWord(ticksPerSecond);
            }
        }
    }

    /// <summary>Lets go of every key and falls silent; the accessory stays attached.</summary>
    public void Stop(IInputPins machine)
    {
        _keys = 0;
        _tapped = 0;
        _remaining = 0;
        _edge = 0;
        Moving = false;
        profile.Receiver.Apply(machine, false);
    }

    /// <summary>An independent copy, a word under way included.</summary>
    internal WirelessInput Copy() => (WirelessInput)MemberwiseClone();

    private void Transmit()
    {
        if (!Moving)
        {
            Moving = true;
            _edge = 0;
            _nextEdge = 0;
            _remaining = 0;
        }
    }

    // A word that has begun to repeat is finished before the next, so that none is lost.
    private void StartWord(ulong cycles)
    {
        _wordStart = cycles;
        int word = _keys | _tapped | _accessory;
        if (_remaining == 0)
        {
            _word = word;
            _tapped = 0;
            _remaining = Repeats;
        }
    }

    private void FinishWord(ulong ticksPerSecond)
    {
        _remaining--;
        _edge = 0;
        _nextEdge = _wordStart + (ticksPerSecond / WordsPerSecond);
        Moving = _remaining != 0 || _keys != 0 || _tapped != 0 || _word != (_keys | _accessory);
    }

    // The word inverted, then the number of its set bits.
    private static int Code(int word)
    {
        int inverted = ~word & ((1 << WirelessHandleProfile.WordBits) - 1);
        int check = BitOperations.PopCount((uint)word) & ((1 << CheckBits) - 1);
        return (inverted << CheckBits) | check;
    }
}
