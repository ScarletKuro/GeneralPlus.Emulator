// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices;
using GeneralPlus.Core.Cpu;

namespace GeneralPlus.Core.Machine;

/// <summary>Loops that wait until a hardware clock has run for long enough.</summary>
internal abstract partial class LoopFastForward : ILoopClock
{
    // Working out a skip costs about as much as executing this many iterations. One
    // short skip says little, as an edge may just be near; several in a row mean
    // that edges come too often for the loop to gain anything.
    private const int WorthwhileIterations = 16;
    private const int ShortSkipsAllowed = 4;

    private readonly LoopReplay _replay;
    private readonly Func<uint, ushort> _startWord;
    private readonly Func<uint, ushort> _endWord;
    // The clock reads of the iteration being recorded, and the count at each.
    private readonly List<LoopClockRead> _clockReads = new();
    private readonly List<ulong> _clockCounts = new();
    // The machine before each instruction of the iteration and after the last.
    // Few loops need them, so a loop is recorded again with them once it reads the clock.
    private readonly List<LoopSnapshot> _snapshots = new();
    private readonly List<(uint Address, ushort Value)> _replayedWords = new();
    private uint _clockLoop = uint.MaxValue;
    private bool _keepsSnapshots;
    private int _shortSkips;

    /// <summary>
    /// Whether a register write only requests a byte of a running clock, which
    /// another register then holds; the write must have no other effect.
    /// </summary>
    /// <param name="address">The register written.</param>
    /// <param name="value">The value written.</param>
    /// <param name="data">The register that receives the byte.</param>
    /// <param name="shift">The byte's position in the count, in bits.</param>
    protected virtual bool ReadsClock(uint address, ushort value, out uint data, out int shift)
    {
        data = 0;
        shift = 0;
        return false;
    }

    /// <summary>The clock's count once the given number of CPU cycles, pending ones included, has passed.</summary>
    protected virtual ulong ClockCountAfter(long cycles) => throw new NotSupportedException("The chip has no such clock.");

    /// <summary>The fewest CPU cycles, pending ones included, after which the clock reaches a count.</summary>
    protected virtual long CyclesUntilClock(ulong count) => throw new NotSupportedException("The chip has no such clock.");

    ulong ILoopClock.CountAfter(long cycles) => ClockCountAfter(cycles);

    long ILoopClock.CyclesUntil(ulong count) => CyclesUntilClock(count);

    private void StartClockRecording()
    {
        _clockReads.Clear();
        _clockCounts.Clear();
        _snapshots.Clear();
        _keepsSnapshots = _target == _clockLoop;
        if (_keepsSnapshots)
        {
            _snapshots.Add(new LoopSnapshot(_cpu.State.Registers, _cpu.ShiftContext, 0));
        }
    }

    private void NoteSnapshot()
    {
        ushort word = _accesses.Count > _firstAccess ? _memory[_accesses[^1].Address] : (ushort)0;
        _snapshots.Add(new LoopSnapshot(_cpu.State.Registers, _cpu.ShiftContext, word));
    }

    /// <summary>Note a register write that reads the clock; false if it is none.</summary>
    private bool NoteClockRead(uint address, ushort value)
    {
        if (!ReadsClock(address, value, out uint data, out int shift))
        {
            return false;
        }
        _clockReads.Add(new LoopClockRead(_accesses.Count - 1, data, shift, _iterationCycles));
        _clockCounts.Add(ClockCountAfter(_cpu.PendingCycles));
        _originalValues.TryAdd(data, _memory[data]);
        return true;
    }

    /// <summary>Skip ahead in a loop that read the clock, if everything it does with the count is understood.</summary>
    private void CompleteClockIteration()
    {
        if (_fixedPoint && !_keepsSnapshots)
        {
            Fingerprint(Inconclusive);
            _clockLoop = _target;
            return;
        }
        FindChangedWords();
        if (!_fixedPoint || !OperandsKnown || _cpu.DefersInterruptSample != _startDefersInterrupts
            || !_cpu.State.MatchesExceptValues(_startState)
            || !_replay.Prepare(CollectionsMarshal.AsSpan(_trace), CollectionsMarshal.AsSpan(_snapshots),
                CollectionsMarshal.AsSpan(_accesses), CollectionsMarshal.AsSpan(_changedWords),
                CollectionsMarshal.AsSpan(_clockReads), CollectionsMarshal.AsSpan(_clockCounts),
                _startWord, _endWord, _peekOperand))
        {
            Fingerprint(NotFixedPoint);
            PostponeLoop();
            return;
        }
        if (!IsConclusive())
        {
            Fingerprint(Inconclusive);
            return;
        }
        _cpu.AcceptLoop(_target);
        ulong visibleEdge = NextVisibleEdge;
        long limit = ((CyclesUntilLimit(out bool reachesVisibleEdge) - 1) / _iterationCycles) - 1;
        long iterations = limit > 0 ? _replay.Run(limit, _cpu.PendingCycles, _iterationCycles, this) : 0;
        if (iterations > 0)
        {
            StoreReplayedValues();
            SkipIterations(iterations);
        }
        FinishSkip(iterations < limit, reachesVisibleEdge, visibleEdge);
        _shortSkips = limit < WorthwhileIterations ? _shortSkips + 1 : 0;
        if (_shortSkips >= ShortSkipsAllowed)
        {
            _shortSkips = 0;
            PostponeLoop();
        }
    }

    private void StoreReplayedValues()
    {
        _replay.StoreRegisters(ref _cpu.State.Registers, ref _cpu.ShiftContext);
        _replay.GetWords(_replayedWords);
        foreach ((uint address, ushort value) in _replayedWords)
        {
            _memory[address] = value;
            _cpu.OnCodeMemoryChanged(address);
        }
    }

    private ushort StartWord(uint address)
    {
        return _originalValues.TryGetValue(address, out ushort value) ? value : _memory[address];
    }

    private ushort EndWord(uint address) => _memory[address];
}
