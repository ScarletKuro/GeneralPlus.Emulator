// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class TouchControllerTests
{
    [Theory]
    [InlineData(0, 100)]
    [InlineData(8, 110)]
    [InlineData(9, 100)]
    public void ConversionSamplesSelectedChannelAndLatchesUntilConsumed(int touchedChannel, int expected)
    {
        var machine = SyntheticMachine.Create();
        machine.CapacitiveTouchMask = (ushort)(1 << touchedChannel);
        machine.Bus.Write(0x7ac1, 0x88);
        machine.Bus.Write(0x7ac0, 1);
        Assert.Equal(0, machine.Bus.Read(0x7ac5));
        for (int step = 0; step < 8; step++)
        {
            machine.StepInstruction();
        }
        Assert.Equal(1, machine.Bus.Read(0x7ac5));
        Assert.Equal(0x80, machine.Bus.Read(0x78a1) & 0x80);
        Assert.Equal(0, machine.Bus.Read(0x7ac0) & 1);
        Assert.Equal(1, machine.Bus.Read(0x7ac8));
        machine.Bus.Write(0x7ac9, 0);
        Assert.Equal(expected, machine.Bus.Read(0x7ac9));
        Assert.Equal(0, machine.Bus.Read(0x7ac8));
        machine.Bus.Write(0x7ac5, 1);
        Assert.Equal(0, machine.Bus.Read(0x78a1) & 0x80);
        machine.Reset();
        Assert.Equal(0, machine.CapacitiveTouchMask);
    }

    [Fact]
    public void ConversionRespectsCycleAndClockDividers()
    {
        var machine = SyntheticMachine.Create();
        machine.Bus.Write(0x7ac2, 1);
        machine.Bus.Write(0x7ac3, 1);
        machine.Bus.Write(0x7ac0, 1);
        machine.StepInstruction();
        Assert.Equal(0, machine.Bus.Read(0x7ac5));
        for (int step = 0; step < 32; step++)
        {
            machine.StepInstruction();
        }
        Assert.Equal(1, machine.Bus.Read(0x7ac5));
    }

    [Fact]
    public void UnattachedExternalSpiTransfersFillAndDrainReceiveFifo()
    {
        var machine = new Gpl951xx();
        machine.Bus.Write(0x7940, 1);
        Assert.Equal(0, machine.Bus.Read(0x7943));
        machine.Bus.Write(0x7942, 0x9f);
        machine.Bus.Write(0x7942, 0);
        Assert.Equal(0, machine.Bus.Read(0x7941));
        Assert.Equal(2, machine.Bus.Read(0x7943));
        Assert.Equal(0xffff, machine.Bus.Read(0x7944));
        Assert.Equal(1, machine.Bus.Read(0x7943));
        Assert.Equal(0xffff, machine.Bus.Read(0x7944));
        Assert.Equal(0, machine.Bus.Read(0x7943));
        machine.Bus.Write(0x7942, 0);
        machine.Bus.Write(0x7940, 0);
        Assert.Equal(0, machine.Bus.Read(0x7943));
    }
}
