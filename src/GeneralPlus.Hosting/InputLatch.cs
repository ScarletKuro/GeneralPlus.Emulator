// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Hosting;

/// <summary>
/// Collects presses and releases while a frame is shown and places them at the
/// same point of the next one, so a game sees them spread over the frame as on
/// the device. Times are in any one unit, such as stopwatch ticks.
/// </summary>
/// <remarks>
/// A game may read its buttons several times a frame and use only some of the
/// reads; changes made always at the start of a frame could then miss every
/// time. A press also lasts at least one frame: a tap can be shorter than the
/// time between two reads.
/// </remarks>
public sealed class InputLatch
{
    private const int InputCount = 32;
    private readonly List<(int Input, bool Down, long Time)> _pending = [];
    // Earliest position of an input's release: where the frame before pressed it.
    private double[] _earliest = new double[InputCount];
    private double[] _nextEarliest = new double[InputCount];
    private uint _held;
    private uint _postponed;
    private long _frameTaken;

    /// <summary>Record a press or release of an input index below 32.</summary>
    public void Set(int input, bool down, long time)
    {
        uint bit = 1u << input;
        if ((_held & bit) != 0 == down)
        {
            return;
        }
        _held ^= bit;
        _pending.Add((input, down, time));
    }

    /// <summary>The changes since the last call, in order, for the frame about to run.</summary>
    public IReadOnlyList<InputChange> TakeFrame(long now)
    {
        long previous = _frameTaken;
        _frameTaken = now;
        if (_pending.Count == 0 && _postponed == 0)
        {
            Array.Clear(_earliest);
            return [];
        }
        var changes = new List<InputChange>();
        // Releases that wait until the press they end has lasted a frame.
        uint released = _postponed;
        uint pressed = 0;
        _postponed = 0;
        foreach ((int input, bool down, long time) in _pending)
        {
            uint bit = 1u << input;
            double position = now > previous ? Math.Clamp((time - previous) / (double)(now - previous), 0, 1) : 0;
            if (!down)
            {
                if ((pressed & bit) != 0)
                {
                    _postponed |= bit;
                }
                else if (position < _earliest[input])
                {
                    released |= bit;
                }
                else
                {
                    Insert(changes, new InputChange(input, false, position));
                }
            }
            else if ((_postponed & bit) != 0)
            {
                // Pressed again before the first press has lasted a frame: they join.
                _postponed &= ~bit;
            }
            else if ((released & bit) != 0 && position <= _earliest[input])
            {
                released &= ~bit;
            }
            else
            {
                pressed |= bit;
                _nextEarliest[input] = position;
                Insert(changes, new InputChange(input, true, position));
            }
        }
        _pending.Clear();
        for (int input = 0; released != 0; input++, released >>= 1)
        {
            if ((released & 1) != 0)
            {
                Insert(changes, new InputChange(input, false, _earliest[input]));
            }
        }
        (_earliest, _nextEarliest) = (_nextEarliest, _earliest);
        Array.Clear(_nextEarliest);
        return changes;
    }

    /// <summary>Forget everything held or pressed.</summary>
    public void Clear()
    {
        _pending.Clear();
        Array.Clear(_earliest);
        _held = 0;
        _postponed = 0;
    }

    // Postponed releases keep their position, so they can fall between new changes.
    private static void Insert(List<InputChange> changes, InputChange change)
    {
        int index = changes.Count;
        while (index > 0 && changes[index - 1].Position > change.Position)
        {
            index--;
        }
        changes.Insert(index, change);
    }
}
