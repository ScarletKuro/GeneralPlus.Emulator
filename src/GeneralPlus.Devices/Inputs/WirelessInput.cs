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
/// is sent at least that often before the next, also when its keys were let go in the meantime.
/// </remarks>
/// <param name="profile">The receiver's pin.</param>
public sealed class WirelessInput(WirelessHandleProfile profile)
{
    private const int CheckBits = 3;
    private const int CodeBits = WirelessHandleProfile.WordBits + CheckBits;
    private const int Repeats = 5;
    private const int RepeatsBeforeNext = 3;
    // More taps than fit are dropped, so that the game never lags far behind the player.
    private const int MostWaiting = 4;
    // Each bit is a mark and a gap, which is twice as long for a zero.
    private const ulong MarksPerSecond = 3200;
    private const ulong WordsPerSecond = 60;
    private int[] _waiting = new int[MostWaiting];
    private int _waitingCount;
    private int _keys;
    private int _accessory;
    private int _word;
    private int _sent = Repeats;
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
        _keys = down ? _keys | bits : _keys & ~bits;
        SendChange();
    }

    /// <summary>Attaches the accessory that closes these contacts in the handle.</summary>
    /// <param name="bits">The bits the accessory sets in the word; 0 for none.</param>
    public void Attach(int bits)
    {
        _accessory = bits;
        SendChange();
    }

    /// <summary>Lets go of every key.</summary>
    public void Release()
    {
        _keys = 0;
        SendChange();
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

    /// <summary>Falls silent at once, with no key held; the accessory stays attached.</summary>
    public void Reset(IInputPins machine)
    {
        _keys = 0;
        _word = _accessory;
        _waitingCount = 0;
        _sent = Repeats;
        _edge = 0;
        Moving = false;
        profile.Receiver.Apply(machine, false);
    }

    /// <summary>An independent copy, a word under way included.</summary>
    internal WirelessInput Copy()
    {
        var copy = (WirelessInput)MemberwiseClone();
        copy._waiting = [.. _waiting];
        return copy;
    }

    private int LastButOne => _waitingCount > 1 ? _waiting[_waitingCount - 2] : _word;

    private int Last => _waitingCount > 0 ? _waiting[_waitingCount - 1] : _word;

    // A word still waiting takes up a change of other keys. One that changes a key back has to
    // follow it, or the game would miss a press or the release between two.
    private void SendChange()
    {
        int word = _keys | _accessory;
        if (word == Last)
        {
            return;
        }
        if (_waitingCount == MostWaiting || (_waitingCount > 0 && ((LastButOne ^ Last) & (Last ^ word)) == 0))
        {
            _waitingCount--;
        }
        if (word != Last)
        {
            _waiting[_waitingCount++] = word;
        }
        if (!Moving)
        {
            Moving = true;
            _edge = 0;
            _nextEdge = 0;
        }
    }

    private void StartWord(ulong cycles)
    {
        _wordStart = cycles;
        if (_waitingCount > 0 && _sent >= RepeatsBeforeNext)
        {
            _word = _waiting[0];
            _waitingCount--;
            Array.Copy(_waiting, 1, _waiting, 0, _waitingCount);
            _sent = 0;
        }
    }

    private void FinishWord(ulong ticksPerSecond)
    {
        _sent++;
        _edge = 0;
        _nextEdge = _wordStart + (ticksPerSecond / WordsPerSecond);
        Moving = _keys != 0 || _waitingCount != 0 || _sent < Repeats;
    }

    // The word inverted, then the number of its set bits.
    private static int Code(int word)
    {
        int inverted = ~word & ((1 << WirelessHandleProfile.WordBits) - 1);
        int check = BitOperations.PopCount((uint)word) & ((1 << CheckBits) - 1);
        return (inverted << CheckBits) | check;
    }
}
