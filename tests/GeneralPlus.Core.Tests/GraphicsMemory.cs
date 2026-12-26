// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Tests;

/// <summary>Memory for a renderer to read tile maps and graphics from.</summary>
internal static class GraphicsMemory
{
    /// <summary>64K words, each worked out from its address.</summary>
    public static ushort[] Create(Func<uint, ushort> contents)
    {
        var memory = new ushort[0x10000];
        for (uint address = 0; address < memory.Length; address++)
        {
            memory[address] = contents(address);
        }
        return memory;
    }
}
