// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951xx;
using GeneralPlus.Devices;
using Xunit;

namespace GeneralPlus.Devices.Tests;

public sealed class MotionContactTests
{
    [Fact]
    public void MovementClocksTheExternalInterruptAndReleaseRestoresTheOpenContact()
    {
        var machine = TestMachine.Create("tamagotchi-smart");
        machine.Bus.Write(0x7865, 4);
        machine.Bus.Write(0x78a6, 0x11);
        var inputs = new DeviceInputs(machine, TestMachine.Controls("tamagotchi-smart"));
        inputs.SetSlot(9, true);
        Assert.Equal(0, machine.Buttons[0] & 1);
        Assert.Equal(0, machine.Bus.Read(0x78a0) & 1);
        Assert.NotNull(inputs.Movement);
        inputs.Movement.Sample(machine, Gpl951xx.TimebaseHz / 16);
        Assert.Equal(1, machine.Buttons[0] & 1);
        Assert.Equal(1, machine.Bus.Read(0x78a0) & 1);
        machine.Bus.Write(0x78a0, 1);
        inputs.Movement.Sample(machine, Gpl951xx.TimebaseHz / 8);
        Assert.Equal(0, machine.Buttons[0] & 1);
        inputs.Release();
        Assert.Equal(1, machine.Buttons[0] & 1);
        inputs.Movement.Sample(machine, Gpl951xx.TimebaseHz);
        Assert.Equal(1, machine.Buttons[0] & 1);
    }

    [Fact]
    public void ManualHoldAndDeviceMovementCombineWithoutReleasingEachOther()
    {
        var machine = TestMachine.Create("tamagotchi-smart");
        var inputs = new DeviceInputs(machine, TestMachine.Controls("tamagotchi-smart"));
        inputs.SetMotionActivity(500);
        inputs.SetMotionHold(true);
        inputs.SetMotionActivity(0);
        Assert.Equal(0, machine.Buttons[0] & 1);
        inputs.SetMotionHold(false);
        Assert.Equal(1, machine.Buttons[0] & 1);
        Assert.Throws<ArgumentException>(() => inputs.SetMotionActivity(1001));
        inputs.SetMotionActivity(1000);
        inputs.ResetHostModels();
        Assert.Equal(1, machine.Buttons[0] & 1);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(15, 1.2, 0)]
    [InlineData(220, 0, 1000)]
    [InlineData(0, 10, 1000)]
    [InlineData(117.5, 0, 500)]
    [InlineData(20.125, 0, 50)]
    public void SensorNoiseIsIgnoredAndPhysicalUnitsProduceBoundedIntensity(double rotation, double acceleration, int expected)
    {
        Assert.Equal(expected, MotionActivity.Measure(rotation, acceleration));
        Assert.Equal(0, MotionActivity.Measure(double.NaN, acceleration));
    }
}
