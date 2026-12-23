// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices;
using GeneralPlus.Core.Cpu;

namespace GeneralPlus.Core.Machine;

/// <summary>Loops that change a few words the same way in every iteration.</summary>
internal abstract partial class LoopFastForward
{
    // Most counter words an iteration may advance.
    private const int CounterLimit = 4;
    // Most words an iteration that leaves registers changed may change.
    private const int ChangedWordLimit = 16;

    private readonly LoopValueFlow _valueFlow;
    // Reads an instruction's second word for the analysis, allocated once.
    private readonly Func<uint, ushort> _peekOperand;
    // The words the last accepted iteration advances, with their steps.
    private readonly List<(uint Address, ushort Step, bool Toggle)> _counters = new();
    // The register the last accepted iteration counts down, if any.
    private LoopRegisterCountdown? _countdown;
    // Analysis state reused for every recorded iteration.
    private readonly List<(uint Address, ushort Start)> _changedWords = new();
    private readonly List<LoopChangedWord> _candidateWords = new();
    // How many iterations after the recorded one repeat it.
    private long _iterationLimit;

    /// <summary>Ports whose data writes only set their latch: they drive nothing modelled.</summary>
    protected virtual ReadOnlySpan<LatchedPort> LatchedPorts => [];

    /// <summary>Whether <see cref="Peek"/> still reads the words the recorded instructions were fetched from.</summary>
    protected virtual bool OperandsKnown => true;

    /// <summary>
    /// Find the words the iteration read before changing them, which it may
    /// count or toggle in; false if there are too many, or one is a register.
    /// </summary>
    private bool FindCounterCandidates()
    {
        ReadOnlySpan<LatchedPort> latched = LatchedPorts;
        FindChangedWords();
        _valueFlow.FindFirstAccesses(CollectionsMarshal.AsSpan(_accesses), latched);
        _candidateWords.Clear();
        foreach ((uint address, ushort start) in CollectionsMarshal.AsSpan(_changedWords))
        {
            // Words the iteration writes before reading are rewritten by the
            // next one; a latched data word is never read back (reads return
            // the latch) and is rewritten the same way.
            if (_valueFlow.WrittenBeforeRead(address) || IsPortData(latched, address))
            {
                continue;
            }
            if (_candidateWords.Count == CounterLimit || (IsRegister(address) && !IsPortLatch(latched, address)))
            {
                return false;
            }
            _candidateWords.Add(new LoopChangedWord(address, start, _memory[address]));
        }
        return true;
    }

    /// <summary>
    /// The same for an iteration that also left registers changed, as delay
    /// loops do. So do most loops that work, such as copies, which cannot
    /// be skipped and are recorded often: this refuses them cheaply. One that
    /// reads no word it changes has no counter those registers could follow.
    /// </summary>
    private bool FindFewCounterCandidates()
    {
        FindChangedWords();
        if (_changedWords.Count > ChangedWordLimit)
        {
            return false;
        }
        _candidateWords.Clear();
        foreach ((uint address, ushort start) in CollectionsMarshal.AsSpan(_changedWords))
        {
            if (IsRegister(address))
            {
                return false;
            }
            if (!ReadsBeforeWriting(address))
            {
                continue;
            }
            if (_candidateWords.Count == CounterLimit)
            {
                return false;
            }
            _candidateWords.Add(new LoopChangedWord(address, start, _memory[address]));
        }
        return _candidateWords.Count != 0;
    }

    private bool ReadsBeforeWriting(uint address)
    {
        foreach (LoopAccess access in CollectionsMarshal.AsSpan(_accesses))
        {
            if (access.Address == address)
            {
                return !access.Write;
            }
        }
        return false;
    }

    /// <summary>
    /// Accept an iteration that left RAM words or GPIO latches changed when it
    /// provably only counts or toggles in them, recording each word and its
    /// step for the skip. Registers it leaves changed must be ones it
    /// overwrites before using.
    /// </summary>
    /// <summary>Whether the iteration is a delay loop that only counts a register down.</summary>
    private bool FindRegisterCountdown()
    {
        if (_accesses.Count != 0
            || !LoopRegisterCountdown.TryFind(CollectionsMarshal.AsSpan(_trace), _startState.Registers, out LoopRegisterCountdown countdown))
        {
            return false;
        }
        _countdown = countdown;
        _iterationLimit = countdown.IterationLimit;
        return true;
    }

    private bool FindCounters()
    {
        ReadOnlySpan<LoopAccess> accesses = CollectionsMarshal.AsSpan(_accesses);
        // Immediates are read when needed. After a bank switch the bank in
        // place need not be the one an instruction ran from: none are known.
        Func<uint, ushort>? operands = OperandsKnown ? _peekOperand : null;
        if (!_valueFlow.Proves(CollectionsMarshal.AsSpan(_trace), accesses, CollectionsMarshal.AsSpan(_candidateWords),
            _comparisons, LatchedPorts, _startState.Registers, _cpu.State.Registers, operands))
        {
            _missesComparison = _valueFlow.MissesComparison;
            return false;
        }
        foreach (LoopChangedWord word in CollectionsMarshal.AsSpan(_candidateWords))
        {
            bool toggle = _valueFlow.Toggled(word.Address);
            _counters.Add((word.Address, toggle ? word.ToggleMask : word.Step, toggle));
        }
        _iterationLimit = _valueFlow.IterationLimit;
        return true;
    }

    private void AdvanceCounters(long iterations)
    {
        if (_countdown is { } countdown)
        {
            ref uint register = ref _cpu.State.Registers[countdown.Register];
            register = (ushort)(register + (ushort)((ulong)iterations * countdown.Step));
        }
        foreach ((uint address, ushort step, bool toggle) in _counters)
        {
            _memory[address] = toggle
                ? (ushort)(_memory[address] ^ ((iterations & 1) != 0 ? step : 0))
                : (ushort)(_memory[address] + (ushort)((ulong)iterations * step));
            _cpu.OnCodeMemoryChanged(address);
        }
    }

    private static bool IsPortData(ReadOnlySpan<LatchedPort> ports, uint address)
    {
        foreach (LatchedPort port in ports)
        {
            if (port.Data == address)
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsPortLatch(ReadOnlySpan<LatchedPort> ports, uint address)
    {
        foreach (LatchedPort port in ports)
        {
            if (port.Latch == address)
            {
                return true;
            }
        }
        return false;
    }
}
