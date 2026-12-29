// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.External;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class MotionSensorTests
{
    [Theory]
    [InlineData(MotionSensorModel.Sh3001, 0x25)]
    [InlineData(MotionSensorModel.Da217, 0x0f)]
    [InlineData(MotionSensorModel.Lis3dh, 0x23)]
    public void AMachineResetRestartsTheSensor(MotionSensorModel model, byte settings)
    {
        var machine = SyntheticMachine.Create();
        machine.ConfigureMotionSensor(new MotionSensorWiring(model, 0x36, new I2cPins(5, 13, 5, 14)));
        Assert.NotNull(machine.MotionSensor);
        byte initial = machine.MotionSensor.ReadRegister(settings);
        machine.MotionSensor.WriteRegister(settings, (byte)(initial ^ 0x30));
        Assert.NotEqual(initial, machine.MotionSensor.ReadRegister(settings));

        machine.Reset();

        Assert.Equal(initial, machine.MotionSensor.ReadRegister(settings));
    }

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
        machine.ConfigureMotionSensor(new MotionSensorWiring(MotionSensorModel.Sh3001, 0x36, new I2cPins(5, 13, 5, 14)));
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
        machine.ConfigureMotionSensor(new MotionSensorWiring(MotionSensorModel.Sh3001, 0x36, new I2cPins(5, 13, 5, 14)));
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

    // The low two bits of a sample are always zero: it is 14 bits wide and left-justified.
    [Fact]
    public void AccelerometerScalesByRangeAndKeepsItsLastSampleWhileSuspended()
    {
        var sensor = new Da217();
        sensor.SetAcceleration(0, 1000, -500);
        Assert.Equal(0x13, sensor.ReadRegister(1));
        Assert.Equal(0, Sample(sensor, 1));
        sensor.WriteRegister(0x11, 0);
        Assert.Equal((0, 0x4000, -0x2000), (Sample(sensor, 0), Sample(sensor, 1), Sample(sensor, 2)));
        sensor.WriteRegister(0x0f, 0x42);
        Assert.Equal(0x1000, Sample(sensor, 1));
        sensor.WriteRegister(0x10, 0x46);
        Assert.Equal((0, -0x800), (Sample(sensor, 1), Sample(sensor, 2)));
        sensor.WriteRegister(0x11, 0x80);
        sensor.SetAcceleration(0, 0, 0);
        Assert.Equal(-0x800, Sample(sensor, 2));
        sensor.WriteRegister(0, 0x24);
        Assert.Equal((0x40, 0x9e), (sensor.ReadRegister(0x0f), sensor.ReadRegister(0x11)));
    }

    [Fact]
    public void TheI2cControllerReadsASensorByteByByteAndResumesMidTransfer()
    {
        var machine = SyntheticMachine.Create();
        machine.ConfigureMotionSensor(new MotionSensorWiring(MotionSensorModel.Da217, 0x27, null));
        Assert.NotNull(machine.MotionSensor);
        machine.MotionSensor.WriteRegister(0x11, 0);
        machine.MotionSensor.SetAcceleration(0, 1000, 0);
        machine.Bus.Write(0x78c6, 1);
        machine.Bus.Write(0x78c0, 0x0080);
        Assert.True(Begin(machine, 0x4e, 0xf0));
        Assert.True(Continue(machine, 0x04));
        Assert.True(Begin(machine, 0x4f, 0xb0));
        machine.Bus.Write(0x78c0, 0x0090);
        Assert.Equal(0x00, machine.Bus.Read(0x78c3));
        byte[] checkpoint = machine.CreateCheckpoint();
        machine.Bus.Write(0x78c0, 0x0010);
        Assert.Equal(0x40, machine.Bus.Read(0x78c3));
        machine.Bus.Write(0x78c1, 0x90);
        Assert.Equal(0, machine.Bus.Read(0x78c1) & 0x20);

        Assert.True(machine.TryRestoreCheckpoint(checkpoint, out string? error), error);
        machine.Bus.Write(0x78c0, 0x0010);
        Assert.Equal(0x40, machine.Bus.Read(0x78c3));
    }

    [Fact]
    public void TheI2cControllerReportsAnUnansweredAddress()
    {
        var machine = SyntheticMachine.Create();
        machine.Bus.Write(0x78c6, 1);
        Assert.False(Begin(machine, 0x4e, 0xf0));
        machine.ConfigureMotionSensor(new MotionSensorWiring(MotionSensorModel.Da217, 0x27, null));
        Assert.False(Begin(machine, 0x4c, 0xf0));
    }

    // Sends an address after a START; the status selects master transmit (0xf0) or receive (0xb0).
    private static bool Begin(Gpl951xx machine, ushort address, ushort status)
    {
        machine.Bus.Write(0x78c3, address);
        machine.Bus.Write(0x78c1, status);
        return Answered(machine);
    }

    private static bool Continue(Gpl951xx machine, ushort value)
    {
        machine.Bus.Write(0x78c3, value);
        machine.Bus.Write(0x78c0, 0x0090);
        return Answered(machine);
    }

    private static bool Answered(Gpl951xx machine)
    {
        Assert.NotEqual(0, machine.Bus.Read(0x78c0) & 0x10);
        return (machine.Bus.Read(0x78c1) & 1) == 0;
    }

    private static int Sample(Da217 sensor, int axis)
    {
        byte low = sensor.ReadRegister((byte)(2 + (axis * 2)));
        return (short)((sensor.ReadRegister((byte)(3 + (axis * 2))) << 8) | low);
    }
}
