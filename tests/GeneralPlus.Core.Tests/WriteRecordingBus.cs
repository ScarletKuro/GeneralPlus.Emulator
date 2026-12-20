// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;

namespace GeneralPlus.Core.Tests;

/// <summary>A bus over a plain word array that records the addresses written through it.</summary>
internal sealed class WriteRecordingBus(ushort[] memory) : CpuBus
{
    public List<uint> Writes { get; } = [];

    public override ushort Read(uint address)
    {
        return memory[address];
    }

    public override void Write(uint address, ushort value)
    {
        Writes.Add(address);
        memory[address] = value;
    }
}
