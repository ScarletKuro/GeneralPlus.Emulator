// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;

namespace GeneralPlus.GhidraCheck;

/// <summary>Memory holding a different value almost everywhere, with one instruction placed in it.</summary>
internal sealed class PatternMemory(uint start, ushort[] instruction) : CpuBus
{
    /// <summary>The words written, in order.</summary>
    public List<(uint Address, ushort Value)> Writes { get; } = [];

    /// <summary>What the memory holds at <paramref name="address"/>; CompareOpcodes.java repeats this formula.</summary>
    public static ushort Pattern(uint address)
    {
        return (ushort)((address * 0x9e37) ^ (address >> 5));
    }

    /// <inheritdoc/>
    public override ushort Read(uint address)
    {
        return address - start < instruction.Length ? instruction[address - start] : Pattern(address);
    }

    /// <inheritdoc/>
    public override void Write(uint address, ushort value)
    {
        Writes.Add((address, value));
    }
}
