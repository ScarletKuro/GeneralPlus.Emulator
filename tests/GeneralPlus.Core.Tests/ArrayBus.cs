// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;

namespace GeneralPlus.Core.Tests;

/// <summary>A bus over a plain word array, for CPU tests without a machine.</summary>
internal sealed class ArrayBus(ushort[] memory) : CpuBus
{
    public override ushort Read(uint address)
    {
        return memory[address];
    }

    public override void Write(uint address, ushort value)
    {
        memory[address] = value;
    }
}
