// SPDX-License-Identifier: GPL-2.0-or-later
using System.Numerics;
using System.Runtime.CompilerServices;

namespace GeneralPlus.Core.Machine;

/// <summary>Reads by peripherals from an address space that one array holds completely.</summary>
internal static class FlatMemory
{
    /// <summary>Reads a word; addresses wrap at the array's length, a power of two.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ushort Read(ushort[] memory, uint address)
    {
        return memory[address & (uint)(memory.Length - 1)];
    }

    /// <summary>The same reads as a delegate, after checking that the length is a power of two.</summary>
    public static Func<uint, ushort> Reader(ushort[] memory)
    {
        ArgumentNullException.ThrowIfNull(memory);
        if (!BitOperations.IsPow2(memory.Length))
        {
            throw new ArgumentException("The memory length must be a power of two.", nameof(memory));
        }
        return address => Read(memory, address);
    }
}
