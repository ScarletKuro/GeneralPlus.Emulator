// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Devices.Tests.Inputs;

public sealed class AccessoryInputTests
{
    [Fact]
    public void SwitchingFromMotionToRotaryReplacesTheSensorAndRoutesPower()
    {
        var machine = SyntheticMachine.Create(timerInterrupt: true);
        HandheldControls controls = DeviceProfileCatalog.Default.Resolve(new RomImage([]), "monster-ball-mecha-nage");
        controls.ConfigureHardware(machine);
        Assert.True(machine.MotionSensor is not null && (machine.Buttons[0] & 15) == 0,
            "The motion board connects its sensor and supplies inactive button levels.");
        var motion = new MotionInput(upright: false);
        motion.Sample(machine, 0);
        Assert.True(machine.MotionSensor.ReadRegister(1) == 0x40 && machine.MotionSensor.ReadRegister(5) == 0,
            "A still sensor reports one g through the screen at the default two-g scale.");
        motion.Gesture(MotionGesture.Throw, 0);
        motion.Sample(machine, Gpl951xx.TimebaseHz / 20);
        Assert.True(machine.MotionSensor.ReadRegister(5) == 0x7f,
            "The forward acceleration pulse saturates at the configured sensor range.");
        motion.Sample(machine, Gpl951xx.TimebaseHz);
        Assert.True(machine.MotionSensor.ReadRegister(1) == 0x40 && machine.MotionSensor.ReadRegister(5) == 0,
            "A completed gesture settles without a stuck motion input.");

        controls = DeviceProfileCatalog.Default.Resolve(new RomImage([]), "sumikko-gacha");
        controls.ConfigureHardware(machine);
        Assert.True(machine.MotionSensor is null && (machine.Bus.Read(0x7860) & 1) == 0,
            "Changing boards disconnects the IMU and connects the LCD synchronization input.");
        Assert.True(controls.ButtonCount == 3 && controls.ButtonIndex("D") == -1,
            "The rotary board exposes three face buttons with power on the confirm button.");
        controls.SetButton(machine, controls.ButtonIndex("B"), true);
        Assert.True(machine.PowerKeyPressed && (machine.Buttons[2] & 0x10) == 0,
            "Confirm drives both its GPIO contact and the dedicated power key.");
        controls.Release(machine);
        Assert.True(!machine.PowerKeyPressed && (machine.Buttons[2] & 0x10) != 0,
            "Releasing confirm releases both its GPIO contact and the power key.");
        controls.SetButton(machine, controls.ButtonIndex("A"), true);
        controls.SetButton(machine, controls.ButtonIndex("C"), true);
        Assert.True((machine.Buttons[2] & 0x180) == 0 && !machine.PowerKeyPressed,
            "Select and cancel drive their separate GPIO contacts without pressing power.");
        controls.Release(machine);
    }

    // A quarter turn of a circle: the hand speeds up to the right, stops there and turns back.
    [Fact]
    public void MovingTheHandSpeedsTheDeviceUpAndSlowsItDown()
    {
        var machine = SyntheticMachine.Create();
        DeviceProfileCatalog.Default.Resolve(new RomImage([]), "monster-ball-mecha-nage").ConfigureHardware(machine);
        Assert.NotNull(machine.MotionSensor);
        var motion = new MotionInput(upright: false);
        motion.SetDirection(1, true, machine);
        ulong start = machine.Cycles;
        motion.Sample(machine, start + Gpl951xx.TimebaseHz / 60);
        Assert.InRange((sbyte)machine.MotionSensor.ReadRegister(3), (sbyte)1, sbyte.MaxValue);
        motion.Sample(machine, start + Gpl951xx.TimebaseHz / 5);
        Assert.InRange((sbyte)machine.MotionSensor.ReadRegister(3), sbyte.MinValue, (sbyte)-1);
        Assert.Equal(0x40, machine.MotionSensor.ReadRegister(1));
    }

    [Fact]
    public void CrankEdgesFollowQuadraturePhasesAndRespectTravelLimits()
    {
        var machine = SyntheticMachine.Create();
        var controls = DeviceProfileCatalog.Default.Resolve(new RomImage([]), "sumikko-gacha");
        controls.ConfigureHardware(machine);
        Assert.True(controls.Rotary is not null, "The rotary board declares its encoder.");
        var rotary = new RotaryInput(controls.Rotary);
        Assert.True(rotary.TransitionsPerSecond == 120, "The handle clicks at a speed the firmware counts in full.");
        Assert.True(controls.Rotary.Phases.SequenceEqual([0, 2, 3, 1]),
            "Clockwise turning leads on the second contact; counterclockwise turning leads on the first.");
        rotary.SetSpeed(120, machine);
        rotary.Sample(machine, 0);
        int previous = Pins();
        var phases = new HashSet<int> { previous };
        rotary.Direction = 1;
        for (int step = 0; step < 4; step++)
        {
            rotary.Sample(machine, (ulong)(step + 1) * Gpl951xx.TimebaseHz / 120);
            int current = Pins();
            Assert.True((current ^ previous) is 1 or 2, "Every quadrature transition changes exactly one contact.");
            phases.Add(current);
            previous = current;
        }
        Assert.True(phases.Count == 4, "Turning the crank traverses all four contact phases.");
        Assert.True(rotary.Position == 4, "Four forward edges advance the encoder four positions.");
        rotary.Direction = -1;
        for (int step = 4; step < 8; step++)
        {
            rotary.Sample(machine, (ulong)(step + 1) * Gpl951xx.TimebaseHz / 120);
            int current = Pins();
            Assert.True((current ^ previous) is 1 or 2, "Reverse turning also changes one contact per edge.");
            previous = current;
        }
        Assert.True(rotary.Position == 0, "Reverse turning returns the encoder to its starting position.");
        rotary.Direction = 0;
        rotary.Sample(machine, Gpl951xx.TimebaseHz);
        Assert.True(Pins() == previous, "Stopping the crank at a detent leaves its contacts there.");
        var limited = new RotaryInput(new RotaryProfile
        {
            Pins = controls.Rotary.Pins,
            Phases = controls.Rotary.Phases,
            MaximumPosition = 3,
        });
        limited.SetSpeed(120, machine);
        ulong limitedCycles = 2 * Gpl951xx.TimebaseHz;
        void TurnLimited(int samples)
        {
            for (int sample = 0; sample < samples; sample++)
            {
                limited.Sample(machine, limitedCycles);
                limitedCycles += Gpl951xx.TimebaseHz / 120;
            }
        }
        limited.TurnBy(10);
        TurnLimited(20);
        Assert.True(limited.Position == 3, "A turn past the travel limit stops at the limit.");
        limited.TurnBy(-2);
        TurnLimited(10);
        Assert.True(limited.Position == 1, "A turn that met the travel limit does not block the movements after it.");
        limited.Direction = 1;
        TurnLimited(10);
        Assert.True(limited.Position == 3, "Held turning works again after a turn met the travel limit.");

        int Pins()
        {
            return (machine.Buttons[4] & 1) | ((machine.Buttons[5] >> 14) & 2);
        }
    }

    [Fact]
    public void SlidingToolsReportIdentityTravelAndInterrupts()
    {
        var machine = SyntheticMachine.Create(timerInterrupt: true);
        var controls = DeviceProfileCatalog.Default.Resolve(new RomImage([]), "sumikko-catch");
        controls.ConfigureHardware(machine);
        var catchInputs = new DeviceInputs(machine, controls);
        Assert.True(controls.ButtonCount == 3 && controls.ButtonIndex("D") == -1,
            "The selector board exposes three face buttons without a fictional tool-touch button.");
        Assert.True(controls.Selector is not null, "The accessory board declares its selector.");
        Assert.True(controls.Selector.Choices.Select(choice => choice.Name)
            .SequenceEqual(["None", "Arm", "Food", "Hand"]),
            "The removable sticks are named independently of its face buttons.");
        catchInputs.SelectAccessory(1);
        Assert.True((machine.Buttons[0] & 0x18) == 0,
            "The Arm stick reports identity three.");
        machine.Bus.Write(0x7865, 4);
        machine.Bus.Write(0x788d, 0x10);
        machine.Bus.Write(0x78a6, 0x33);
        ulong catchCycles = machine.Cycles;
        catchInputs.MoveAccessory(4);
        RotaryInput? encoder = catchInputs.Rotary;
        Assert.NotNull(encoder);
        machine.Bus.Write(0x78a0, 0xffff);
        Tick(1);
        Assert.True(encoder.Position == 0, "Stick contacts settle before the first movement edge.");
        Tick(20);
        Assert.True(encoder.Position == 4 && (machine.Bus.Read(0x78a0) & 3) == 3,
            "Pushing a stick drives both quadrature contacts and the firmware's external interrupts.");
        catchInputs.MoveAccessory(20);
        catchInputs.Release();
        Tick(16);
        Assert.True(encoder.Position == 20 && catchInputs.SelectedAccessory == 1,
            "Releasing held inputs lets the stick reach the depth it was pushed to, and keeps it.");
        Assert.Throws<ArgumentException>(() => catchInputs.MoveAccessory(21));

        // The next stick waits until the last one is out and the slot was empty for three frames.
        catchInputs.SelectAccessory(2);
        catchInputs.MoveAccessory(3);
        Tick(10);
        Assert.True(encoder.Position == 10 && (machine.Buttons[0] & 0x18) == 0, "The Arm stick is pulled out at its own speed.");
        Tick(11);
        Assert.True((machine.Buttons[0] & 0x18) == 0x18, "The slot is empty between two sticks.");
        Tick(12);
        Assert.True((machine.Buttons[0] & 0x18) == 0x10, "The Food stick reports identity one.");
        Tick(20);
        Assert.True(encoder.Position == 3, "The new stick goes on to where it was pushed.");
        catchInputs.SelectAccessory(3);
        Tick(17);
        Assert.True((machine.Buttons[0] & 0x18) == 8, "The Hand stick reports identity two.");
        catchInputs.SelectAccessory(0);
        Tick(1);
        Assert.True(encoder.Position == 0 && (machine.Buttons[0] & 0x18) == 0x18, "An empty slot releases the identity contacts.");
        Assert.Throws<ArgumentException>(() => catchInputs.MoveAccessory(1));

        void Tick(int samples)
        {
            for (int sample = 0; sample < samples; sample++)
            {
                catchCycles += Gpl951xx.TimebaseHz / 120;
                machine.SampleInputs?.Invoke(catchCycles);
            }
        }
    }
}
