// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Chips.Gpl951xx;
using Xunit;

namespace GeneralPlus.Core.Tests;

/// <summary>DIVQ: sixteen steps divide MR (R4:R3) by R2, leaving the quotient in R3.</summary>
public sealed class DivqTests
{
    [Theory]
    // A timer preload from a calibrated clock times 1024 and half a 48 kHz rate.
    [InlineData(0x02dc, 0x9000, 24000, 2000)]
    [InlineData(0x0000, 100, 7, 14)]
    [InlineData(0x0001, 0x0000, 2, 0x8000)]
    public void SixteenStepsDivideTheWholeThirtyTwoBitDividend(int high, int low, int divisor, int quotient)
    {
        var memory = new ushort[0x400000];
        memory[0x8fff] = 0x8000;
        Array.Fill(memory, (ushort)0xf163, 0x8000, 16);
        var cpu = new UnspCpu(new ArrayBus(memory), Gpl951xx.MemoryLayout);
        cpu.Reset();
        cpu.State.Registers[4] = (uint)high;
        cpu.State.Registers[3] = (uint)low;
        cpu.State.Registers[2] = (uint)divisor;

        for (int step = 0; step < 16; step++)
        {
            cpu.Step();
        }

        Assert.Equal((uint)quotient, cpu.State.Registers[3]);
        Assert.Equal((uint)divisor, cpu.State.Registers[2]);
    }
}
