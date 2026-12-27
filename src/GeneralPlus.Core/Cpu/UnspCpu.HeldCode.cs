// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.CompilerServices;

namespace GeneralPlus.Core.Cpu;

// Instruction words the CPU still has after memory changed, as from an instruction cache.
// Only its fetches see them; data accesses and other bus masters read memory.
public sealed partial class UnspCpu
{
    private ushort[] _heldCode = [];
    private uint _heldCodeStart;
    private uint _heldCodeCount;

    // Whether fetches take the slow path: words are held or fetches have wait states.
    // Decoded blocks, which are read from memory, do not run then.
    private bool _specialFetches;

    /// <summary>Takes instructions in a range from the given words, not from memory, until <see cref="ReleaseCode"/>.</summary>
    internal void HoldCode(uint start, ushort[] words, int count)
    {
        _heldCode = words;
        _heldCodeStart = start;
        _heldCodeCount = (uint)count;
        UpdateSpecialFetches();
    }

    /// <summary>Takes all instructions from memory again.</summary>
    internal void ReleaseCode()
    {
        _heldCodeCount = 0;
        UpdateSpecialFetches();
    }

    /// <summary>The held instruction word at an address; false where instructions come from memory.</summary>
    internal bool TryPeekHeldCode(uint address, out ushort word)
    {
        uint index = address - _heldCodeStart;
        bool held = index < _heldCodeCount;
        word = held ? _heldCode[index] : (ushort)0;
        return held;
    }

    private void UpdateSpecialFetches()
    {
        _specialFetches = _heldCodeCount != 0 || MemoryWaitCycles is not null;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private ushort ReadSpecialInstructionWord(uint address)
    {
        AddMemoryWait(address, CpuMemoryAccess.Instruction);
        if (!TryPeekHeldCode(address, out ushort word))
        {
            return ReadMemory(address);
        }
        _memoryObservation?.ReportFetch(address, word); // The bus, which reports the others, is not read.
        return word;
    }
}
