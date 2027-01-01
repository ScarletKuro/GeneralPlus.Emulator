// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;

namespace GeneralPlus.Core.Machine;

/// <summary>Checks the bus effects of one recorded iteration.</summary>
internal abstract partial class LoopFastForward
{
    // Value of each written address before the iteration's first write.
    private readonly LoopAddressMap<ushort> _originalValues;
    // The data accesses of the iteration, in order.
    private readonly List<LoopAccess> _accesses = new();
    // Whether every access so far can be repeated without another effect.
    private bool _fixedPoint;

    /// <summary>Whether a register read has no side effect and gives the same value until the next visible edge.</summary>
    protected virtual bool RepeatsRegisterRead(uint address) => false;

    /// <summary>Whether writing a register again, with the values the iteration writes, has no further effect.</summary>
    protected virtual bool RepeatsRegisterWrite(uint address, ushort old, ushort value) => false;

    /// <summary>Whether the iteration wrote the address at any point.</summary>
    protected bool Wrote(uint address)
    {
        return _originalValues.ContainsKey(address);
    }

    /// <summary>The iteration being recorded did something its accesses do not show, so the next ones may not repeat it.</summary>
    public void NoteHiddenEffect() => _fixedPoint = false;

    private static bool IsRegister(uint address)
    {
        return address is >= RegisterMap.First and <= RegisterMap.Last;
    }

    private void ClearAccesses()
    {
        _fixedPoint = true;
        _originalValues.Clear();
        _accesses.Clear();
    }

    /// <summary>Lists the written addresses that no longer hold their starting value, with that value.</summary>
    private void FindChangedWords()
    {
        _changedWords.Clear();
        foreach (uint address in _originalValues.Addresses)
        {
            _originalValues.TryGetValue(address, out ushort value);
            if (_memory[address] != value)
            {
                _changedWords.Add((address, value));
            }
        }
    }

    /// <summary>Whether every written address holds its starting value again.</summary>
    private bool MemoryRestored()
    {
        foreach (uint address in _originalValues.Addresses)
        {
            _originalValues.TryGetValue(address, out ushort value);
            if (_memory[address] != value)
            {
                return false;
            }
        }
        return true;
    }

    void IBusAccessObserver.ObserveWrite(uint address, ushort old, ushort value)
    {
        _accesses.Add(new LoopAccess(address, Write: true));
        // RAM may change during the iteration (stack frames of calls) as long
        // as it ends unchanged; most register writes have effects.
        bool register = IsRegister(address);
        if (register && NoteClockRead(address, value))
        {
            return;
        }
        if (register && !RepeatsRegisterWrite(address, old, value))
        {
            _fixedPoint = false;
            return;
        }
        _originalValues.TryAdd(address, old);
        if (register)
        {
            foreach (LatchedPort port in LatchedPorts)
            {
                if (port.Data == address)
                {
                    // A data write also stores into the latch.
                    _originalValues.TryAdd(port.Latch, _memory[port.Latch]);
                }
            }
        }
    }

    void IBusAccessObserver.ObserveRegisterRead(uint address)
    {
        _accesses.Add(new LoopAccess(address, Write: false));
        if (!RepeatsRegisterRead(address))
        {
            _fixedPoint = false;
        }
    }

    void IBusAccessObserver.ObserveRamRead(uint address)
    {
        // Code in RAM is fetched through the bus too. Fetches are no data
        // accesses; a data read of the running instruction gives the same
        // word every time, as an iteration that writes to its code is refused.
        if (address - _nextAddress < UnspCpu.LongestInstruction)
        {
            return;
        }
        _accesses.Add(new LoopAccess(address, Write: false));
    }
}
