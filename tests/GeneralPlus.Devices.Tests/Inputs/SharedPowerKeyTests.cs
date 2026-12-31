// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Devices.Tests.Inputs;

public sealed class SharedPowerKeyTests
{
    [Fact]
    public void ThePowerKeyStaysHeldUntilTheLastInputSharingItIsReleased()
    {
        var machine = SyntheticMachine.Create(timerInterrupt: true);
        HandheldControls controls = TestProfiles.Catalog.Resolve(new RomImage([]), "punirunes-sanrio");
        controls.ConfigureHardware(machine);
        Assert.False(machine.PowerKeyPressed);
        Assert.Equal(0, machine.Buttons[5] & 0xe000);
        Assert.Equal(0, machine.Buttons[1] & 0x3e);

        controls.SetButton(machine, controls.ButtonIndex("B"), true);
        controls.SetDirection(machine, 0, true);
        Assert.True(machine.PowerKeyPressed);
        controls.SetButton(machine, controls.ButtonIndex("B"), false);
        Assert.True(machine.PowerKeyPressed);
        controls.SetDirection(machine, 0, false);
        Assert.False(machine.PowerKeyPressed);
    }

    [Fact]
    public void TheFingerStaysInsideWhenItSwitchesTheDeviceOn()
    {
        var machine = SyntheticMachine.Create(timerInterrupt: true);
        HandheldControls controls = TestProfiles.Catalog.Resolve(new RomImage([]), "punirunes-sanrio");
        controls.ConfigureHardware(machine);
        machine.Bus.Write(0x7809, 0x4000);
        machine.Bus.Write(0x7809, 0);
        Assert.True(machine.Sleeping);

        controls.SetButton(machine, 3, true);
        Assert.True(machine.Sleeping);
        controls.SetDirection(machine, 0, true);
        Assert.False(machine.Sleeping);
        Assert.Equal(0x30, machine.Buttons[1] & 0x3e);
    }

    [Fact]
    public void AnInputSharingThePowerKeyNeedsAPinOfItsOwn()
    {
        InputSignal power = new() { Type = "powerKey" };
        InputSignal pin = new() { Port = "A", Bit = 1, ActiveLow = true };
        Profile(new() { ["A"] = [power, pin], ["B"] = [power, pin with { Bit = 2 }] }).Validate(ChipFamily.Gpl951xx);
        Assert.Throws<InvalidDataException>(() =>
            Profile(new() { ["A"] = [power, pin], ["B"] = [power] }).Validate(ChipFamily.Gpl951xx));
        Assert.Throws<InvalidDataException>(() =>
            Profile(new() { ["A"] = [power, pin], ["B"] = [power, pin] }).Validate(ChipFamily.Gpl951xx));
    }

    private static DeviceProfile Profile(Dictionary<string, InputSignal[]> buttons) =>
        new() { Id = "board", Name = "Board", Buttons = buttons };
}
