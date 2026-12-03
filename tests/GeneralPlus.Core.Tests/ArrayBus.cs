// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;

namespace GeneralPlus.Core.Tests;

/// <summary>A bus over a plain word array, for CPU tests without a machine.</summary>
internal sealed class ArrayBus(ushort[] memory) : ICpuBus
{
    public ushort Read(uint address)
    {
        return memory[address];
    }

    public void Write(uint address, ushort value)
    {
        memory[address] = value;
    }
}
