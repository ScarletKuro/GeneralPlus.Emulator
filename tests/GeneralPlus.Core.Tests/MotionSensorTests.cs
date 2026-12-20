// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.External;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class MotionSensorTests
{
    [Fact]
    public void GyroscopeRangeControlsSensitivityAndSaturation()
    {
        var sensor = new Sh3001();
        sensor.SetRotation(125, 0, 0);
        Assert.Equal(0x00, sensor.ReadRegister(6));
        Assert.Equal(0x08, sensor.ReadRegister(7));
        sensor.WriteRegister(0x8f, 2);
        Assert.Equal(0xff, sensor.ReadRegister(6));
        Assert.Equal(0x7f, sensor.ReadRegister(7));
        sensor.SetRotation(-125, 0, 0);
        Assert.Equal(0x00, sensor.ReadRegister(6));
        Assert.Equal(0x80, sensor.ReadRegister(7));
    }

    [Fact]
    public void GpioI2cReadsIdentityAndRejectsOtherAddresses()
    {
        var machine = SyntheticMachine.Create();
        machine.ConfigureMotionSensor(5, 13, 5, 14);
        var master = new I2cTestMaster(machine);
        master.Start();
        Assert.False(master.Write(0x68));
        master.Stop();
        master.Start();
        Assert.True(master.Write(0x6c));
        Assert.True(master.Write(0x0f));
        master.Start();
        Assert.True(master.Write(0x6d));
        Assert.Equal(0x61, master.Read());
        master.Stop();
    }

    [Fact]
    public void SensorSupportsSequentialSamplesAndCheckpointDuringTransfer()
    {
        var machine = SyntheticMachine.Create();
        machine.ConfigureMotionSensor(5, 13, 5, 14);
        Assert.NotNull(machine.MotionSensor);
        machine.MotionSensor.SetAcceleration(1000, -1000, 0);
        var master = new I2cTestMaster(machine);
        master.Start();
        Assert.True(master.Write(0x6c));
        Assert.True(master.Write(0x25));
        Assert.True(master.Write(3));
        master.Stop();
        master.Start();
        Assert.True(master.Write(0x6c));
        Assert.True(master.Write(0));
        master.Start();
        Assert.True(master.Write(0x6d));
        Assert.Equal(0x00, master.Read(acknowledge: true));
        byte[] checkpoint = machine.CreateCheckpoint();
        Assert.Equal(0x10, master.Read(acknowledge: true));
        Assert.Equal(0x00, master.Read(acknowledge: true));
        Assert.Equal(0xf0, master.Read());
        master.Stop();

        Assert.True(machine.TryRestoreCheckpoint(checkpoint, out string? error), error);
        Assert.Equal(0x10, master.Read(acknowledge: true));
        Assert.Equal(0x00, master.Read(acknowledge: true));
        Assert.Equal(0xf0, master.Read());
        master.Stop();
    }
}
