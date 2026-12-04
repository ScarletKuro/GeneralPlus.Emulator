// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

public sealed class DeviceInputTests
{
    [Fact]
    public void MicrophoneCanBeHeldOrDrivenWithSignedLevels()
    {
        var machine = TestMachine.Create("monster-ball");
        var inputs = new DeviceInputs(machine, TestMachine.Controls("monster-ball"));
        inputs.Apply(new InputCommand("microphone"));
        Assert.Equal(30000, machine.MicrophoneSample);
        inputs.Apply(new InputCommand("microphone.level", -100));
        Assert.Equal(-100, machine.MicrophoneSample);
        inputs.Apply(new InputCommand("release"));
        Assert.Equal(0, machine.MicrophoneSample);
    }

    [Fact]
    public void SwordIdentityAndPartialDepthUseTimedEncoder()
    {
        var machine = TestMachine.Create("kenshi-no-michi");
        var inputs = new DeviceInputs(machine, TestMachine.Controls("kenshi-no-michi"));
        inputs.Apply(new InputCommand("sword.select", 2));
        inputs.Apply(new InputCommand("sword.depth", 8));
        for (int frame = 0; frame < 10; frame++)
        {
            machine.RunFrame();
        }
        Assert.Equal(2, inputs.Sword!.Sword);
        Assert.Equal(8, inputs.Sword.Depth);
        Assert.Throws<ArgumentException>(() => inputs.Apply(new InputCommand("sword.select", 3)));
        inputs.Apply(new InputCommand("sword.depth", 0));
        for (int frame = 0; frame < 3; frame++)
        {
            machine.RunFrame();
        }
        Assert.Equal(0, inputs.Sword.Depth);
    }

    [Fact]
    public void RotaryDirectionsDriveTimedContactsAndReleaseStopsThem()
    {
        var machine = TestMachine.Create("sumikko-gacha");
        var inputs = new DeviceInputs(machine, TestMachine.Controls("sumikko-gacha"));
        inputs.Apply(new InputCommand("direction.right"));
        Assert.Equal(1, inputs.Rotary!.Direction);
        machine.RunFrame();
        inputs.Apply(new InputCommand("direction.right", 0));
        Assert.Equal(0, inputs.Rotary.Direction);
        inputs.Apply(new InputCommand("rotary.direction", -1));
        Assert.Equal(-1, inputs.Rotary.Direction);
        inputs.Apply(new InputCommand("release"));
        Assert.Equal(0, inputs.Rotary.Direction);
    }

    [Fact]
    public void EveryConfiguredDeviceSupportsItsDeclaredSemanticActions()
    {
        foreach (HandheldControls controls in GeneralPlus.Devices.DeviceProfileCatalog.LoadDirectory(
            System.IO.Path.Combine(AppContext.BaseDirectory, "profiles")).Profiles)
        {
            var machine = TestMachine.Create(controls.Id);
            var inputs = new DeviceInputs(machine, controls);
            inputs.Apply(new InputCommand("button." + controls.ButtonId(0)));
            inputs.Apply(new InputCommand("button." + controls.ButtonId(0), 0));
            if (controls.HasMotion)
            {
                inputs.Apply(new InputCommand("direction.left"));
                inputs.Apply(new InputCommand("motion.shake"));
                machine.RunFrame();
                inputs.Apply(new InputCommand("motion.throw"));
            }
            if (controls.HasSelector)
            {
                inputs.Apply(new InputCommand("selector.select", controls.Definition.Selector!.Choices.Length - 1));
            }
            inputs.Apply(new InputCommand("release"));
        }
    }

    [Theory]
    [InlineData("motion.shake", 1)]
    [InlineData("microphone", 1)]
    [InlineData("sword.depth", 1)]
    [InlineData("selector.select", 0)]
    [InlineData("button.B", 2)]
    public void UnsupportedOrMalformedInputsFailExplicitly(string action, int value)
    {
        var machine = TestMachine.Create();
        var inputs = new DeviceInputs(machine, TestMachine.Controls("chiikawa"));
        Assert.Throws<ArgumentException>(() => inputs.Apply(new InputCommand(action, value)));
    }
}
