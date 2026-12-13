// SPDX-License-Identifier: GPL-2.0-or-later
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class GpioLatchTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void KeyLatchSamplesInputPinsAndOutputDrivers(int port)
    {
        var machine = SyntheticMachine.Create();
        uint data = (uint)(0x7860 + port * 8);
        machine.Bus.Write(data + 1, 0x0080);
        machine.Bus.Write(data + 2, 0x00c0);
        machine.SetButton(0, true, port, 2);

        Assert.Equal(0xffbb, machine.Bus.Read(data + 6));
        machine.SetButton(0, false, port, 2);
        Assert.Equal(0xffbf, machine.Bus.Read(data + 6));
        Assert.Equal(0x0080, machine.Bus.Read(data + 1));
        machine.Bus.Write(data, 0x0040);
        Assert.Equal(0xff7f, machine.Bus.Read(data + 6));
    }

    [Fact]
    public void ResumedKeyReleasePollCanFinishAndTheNextPressWakesTheCpu()
    {
        var machine = SyntheticMachine.Create();
        machine.SetButton(0, true, 1, 2);
        machine.RunFrame();
        byte[] checkpoint = machine.CreateCheckpoint();
        var resumed = SyntheticMachine.Create();
        Assert.True(resumed.TryRestoreCheckpoint(checkpoint, out string? error), error);

        // Host inputs resume released. Firmware samples this latch before sleeping.
        Assert.Equal(4, resumed.Bus.Read(0x786e) & 4);
        resumed.Bus.Write(0x786f, 4);
        resumed.Bus.Write(0x78a7, 0x0400);
        resumed.Bus.Write(0x780d, 0x500a);
        Assert.True(resumed.Sleeping);
        resumed.SetButton(0, true, 1, 2);
        Assert.False(resumed.Sleeping);
    }
}
