// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices;
using GeneralPlus.Core.Cpu;

namespace GeneralPlus.Core.Machine;

/// <summary>Loops that change a few words the same way in every iteration.</summary>
internal abstract partial class LoopFastForward
{
    // Most counter words an iteration may advance.
    private const int CounterLimit = 4;

    private readonly LoopValueFlow? _valueFlow;
    // Reads an instruction's second word for the analysis, allocated once.
    private readonly Func<uint, ushort> _peekOperand;
    // The words the last accepted iteration advances, with their steps.
    private readonly List<(uint Address, ushort Step, bool Toggle)> _counters = new();
    // Analysis state reused for every recorded iteration.
    private readonly List<(uint Address, ushort Start)> _changedWords = new();
    private readonly List<(uint Address, ushort ToggleMask)> _candidateWords = new();

    /// <summary>Ports whose data writes only set their latch: they drive nothing modelled.</summary>
    protected virtual ReadOnlySpan<LatchedPort> LatchedPorts => [];

    /// <summary>Whether <see cref="Peek"/> still reads the words the recorded instructions were fetched from.</summary>
    protected virtual bool OperandsKnown => true;

    /// <summary>
    /// Accept an iteration that left RAM words or GPIO latches changed when it
    /// provably only counts or toggles in them, recording each word and its
    /// step for the skip.
    /// </summary>
    private bool FindCounters()
    {
        if (_valueFlow is null)
        {
            return false;
        }
        ReadOnlySpan<LoopAccess> accesses = CollectionsMarshal.AsSpan(_accesses);
        ReadOnlySpan<LatchedPort> latched = LatchedPorts;
        FindChangedWords();
        _valueFlow.FindFirstAccesses(accesses, latched);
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
            if (_candidateWords.Count == CounterLimit || (address >= RegisterMap.First && !IsPortLatch(latched, address)))
            {
                return false;
            }
            _candidateWords.Add((address, (ushort)(start ^ _memory[address])));
        }
        // Immediates are read when needed. After a bank switch the bank in
        // place need not be the one an instruction ran from: none are known.
        Func<uint, ushort>? operands = OperandsKnown ? _peekOperand : null;
        if (!_valueFlow.Proves(CollectionsMarshal.AsSpan(_trace), accesses, CollectionsMarshal.AsSpan(_candidateWords), latched, operands))
        {
            return false;
        }
        foreach ((uint address, ushort start) in CollectionsMarshal.AsSpan(_changedWords))
        {
            foreach ((uint candidate, ushort toggleMask) in CollectionsMarshal.AsSpan(_candidateWords))
            {
                if (candidate == address)
                {
                    bool toggle = _valueFlow.Toggled(address);
                    _counters.Add((address, toggle ? toggleMask : (ushort)(_memory[address] - start), toggle));
                }
            }
        }
        return true;
    }

    private void AdvanceCounters(long iterations)
    {
        foreach ((uint address, ushort step, bool toggle) in _counters)
        {
            _memory[address] = toggle
                ? (ushort)(_memory[address] ^ ((iterations & 1) != 0 ? step : 0))
                : (ushort)(_memory[address] + (ushort)((ulong)iterations * step));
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
