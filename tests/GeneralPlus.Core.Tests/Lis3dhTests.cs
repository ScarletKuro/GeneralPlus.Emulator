// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.External;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class Lis3dhTests
{
    [Theory]
    [InlineData(0x47, 0x88, 1000, 0x3e80)]
    [InlineData(0x47, 0x88, -1000, -0x3e80)]
    [InlineData(0x47, 0x88, 3000, 0x7ff0)]
    [InlineData(0x47, 0x98, 1000, 0x1f40)]
    [InlineData(0x47, 0x00, 1003, 0x3e80)]
    [InlineData(0x4f, 0x00, 1000, 0x3e00)]
    [InlineData(0x46, 0x88, 1000, 0)]
    public void RangeResolutionAndAxisEnableShapeASample(int control1, int control4, int acceleration, int expected)
    {
        var sensor = new Lis3dh();
        sensor.SetAcceleration(acceleration, 0, 0);
        sensor.WriteRegister(0x20, (byte)control1);
        sensor.WriteRegister(0x23, (byte)control4);
        Assert.Equal((short)expected, Sample(sensor));
    }

    [Fact]
    public void PoweringDownKeepsTheLastSample()
    {
        var sensor = new Lis3dh();
        Assert.Equal(0x33, sensor.ReadRegister(0x0f));
        Assert.Equal(0, sensor.ReadRegister(0x27));
        sensor.WriteRegister(0x20, 0x47);
        sensor.WriteRegister(0x23, 0x88);
        Assert.Equal(0x0f, sensor.ReadRegister(0x27));
        sensor.SetAcceleration(500, 0, 0);
        sensor.WriteRegister(0x20, 0x07);
        sensor.SetAcceleration(-500, 0, 0);
        Assert.Equal(500 << 4, Sample(sensor));
    }

    [Theory]
    [InlineData(0x28, 0x80, 0x80)]
    [InlineData(0xa8, 0x80, 0x3e)]
    public void OnlyAnAddressWithItsTopBitSetMovesOn(int address, int first, int second)
    {
        Gpl951xx machine = SyntheticMachine.Create();
        machine.ConfigureMotionSensor(new MotionSensorWiring(MotionSensorModel.Lis3dh, 0x19, new I2cPins(5, 13, 5, 14)));
        Assert.NotNull(machine.MotionSensor);
        machine.MotionSensor.WriteRegister(0x20, 0x47);
        machine.MotionSensor.WriteRegister(0x23, 0x88);
        machine.MotionSensor.SetAcceleration(1000, 0, 0);
        var master = new I2cTestMaster(machine);
        master.Start();
        Assert.True(master.Write(0x32));
        Assert.True(master.Write((byte)address));
        master.Start();
        Assert.True(master.Write(0x33));
        Assert.Equal(first, master.Read(acknowledge: true));
        Assert.Equal(second, master.Read());
        master.Stop();
    }

    private static short Sample(Lis3dh sensor) => (short)(sensor.ReadRegister(0x28) | (sensor.ReadRegister(0x29) << 8));
}
