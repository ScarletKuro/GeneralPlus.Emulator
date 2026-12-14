// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics.CodeAnalysis;
using GeneralPlus.Core.Hardware;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

internal static class AccessoryInputTests
{
    public static void Run()
    {
        var machine = SyntheticMachine.Create();
        HandheldControls controls = DeviceProfileCatalog.Default.Resolve([], "monster-ball-mecha-nage");
        controls.ConfigureHardware(machine);
        Expect(machine.MotionSensor is not null && (machine.Buttons[0] & 15) == 0,
            "The motion board connects its sensor and supplies inactive button levels.");
        var motion = new MotionInput();
        motion.Sample(machine, 0);
        Expect(machine.MotionSensor.ReadRegister(5) == 0x40,
            "A still sensor reports one g at the default two-g scale.");
        motion.Gesture(throwing: true, 0);
        motion.Sample(machine, Gpl951xx.TimebaseHz / 10);
        Expect(machine.MotionSensor.ReadRegister(5) == 0, "A throw starts with free fall.");
        motion.Sample(machine, Gpl951xx.TimebaseHz * 3 / 10);
        Expect(machine.MotionSensor.ReadRegister(3) == 0x7f,
            "The forward acceleration pulse saturates at the configured sensor range.");
        motion.Sample(machine, Gpl951xx.TimebaseHz);
        Expect(machine.MotionSensor.ReadRegister(3) == 0 && machine.MotionSensor.ReadRegister(5) == 0x40,
            "A completed gesture settles without a stuck motion input.");

        controls = DeviceProfileCatalog.Default.Resolve([], "sumikko-gacha");
        controls.ConfigureHardware(machine);
        Expect(machine.MotionSensor is null && (machine.Bus.Read(0x7860) & 1) == 0,
            "Changing boards disconnects the IMU and connects the LCD synchronization input.");
        Expect(controls.ButtonCount == 3 && controls.ButtonIndex("D") == -1,
            "The rotary board exposes three face buttons with power on the confirm button.");
        controls.SetButton(machine, controls.ButtonIndex("B"), true);
        Expect(machine.PowerKeyPressed && (machine.Buttons[2] & 0x10) == 0,
            "Confirm drives both its GPIO contact and the dedicated power key.");
        controls.Release(machine);
        Expect(!machine.PowerKeyPressed && (machine.Buttons[2] & 0x10) != 0,
            "Releasing confirm releases both its GPIO contact and the power key.");
        controls.SetButton(machine, controls.ButtonIndex("A"), true);
        controls.SetButton(machine, controls.ButtonIndex("C"), true);
        Expect((machine.Buttons[2] & 0x180) == 0 && !machine.PowerKeyPressed,
            "Select and cancel drive their separate GPIO contacts without pressing power.");
        controls.Release(machine);
        Expect(controls.Definition.Rotary is not null, "The rotary board declares its encoder.");
        var rotary = new RotaryInput(controls.Definition.Rotary);
        Expect(rotary.TransitionsPerSecond == 12, "The handle starts at a gentle menu selection speed.");
        Expect(controls.Definition.Rotary.Phases.SequenceEqual([0, 2, 3, 1]),
            "Clockwise turning leads on the second contact; counterclockwise turning leads on the first.");
        rotary.SetSpeed(120, 0);
        rotary.Sample(machine, 0);
        int previous = Pins();
        var phases = new HashSet<int> { previous };
        rotary.Direction = 1;
        for (int step = 0; step < 4; step++)
        {
            rotary.Sample(machine, (ulong)(step + 1) * Gpl951xx.TimebaseHz / 120);
            int current = Pins();
            Expect((current ^ previous) is 1 or 2, "Every quadrature transition changes exactly one contact.");
            phases.Add(current);
            previous = current;
        }
        Expect(phases.Count == 4, "Turning the crank traverses all four contact phases.");
        Expect(rotary.Position == 4, "Four forward edges advance the encoder four positions.");
        rotary.Direction = -1;
        for (int step = 4; step < 8; step++)
        {
            rotary.Sample(machine, (ulong)(step + 1) * Gpl951xx.TimebaseHz / 120);
            int current = Pins();
            Expect((current ^ previous) is 1 or 2, "Reverse turning also changes one contact per edge.");
            previous = current;
        }
        Expect(rotary.Position == 0, "Reverse turning returns the encoder to its starting position.");
        rotary.Direction = 0;
        rotary.Sample(machine, Gpl951xx.TimebaseHz);
        Expect(Pins() == previous, "Stopping the crank preserves its physical contact position.");
        var limited = new RotaryInput(new RotaryProfile
        {
            Pins = controls.Definition.Rotary.Pins,
            Phases = controls.Definition.Rotary.Phases,
            MaximumPosition = 3,
        });
        limited.SetSpeed(120, 0);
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
        Expect(limited.Position == 3, "A turn past the travel limit stops at the limit.");
        limited.TurnBy(-2);
        TurnLimited(10);
        Expect(limited.Position == 1, "A turn that met the travel limit does not block the movements after it.");
        limited.Direction = 1;
        TurnLimited(10);
        Expect(limited.Position == 3, "Held turning works again after a turn met the travel limit.");

        controls = DeviceProfileCatalog.Default.Resolve([], "sumikko-catch");
        controls.ConfigureHardware(machine);
        var catchInputs = new DeviceInputs(machine, controls);
        Expect(controls.ButtonCount == 3 && controls.ButtonIndex("D") == -1,
            "Sumikko Catch exposes three face buttons without a fictional tool-touch button.");
        Expect(controls.Definition.Selector is not null, "The accessory board declares its selector.");
        Expect(controls.Definition.Selector.Choices.Select(choice => choice.Name)
            .SequenceEqual(["None", "Arm", "Food", "Hand"]),
            "Catch's removable sticks are named independently of its face buttons.");
        catchInputs.SelectAccessory(1);
        Expect((machine.Buttons[0] & 0x18) == 0,
            "The Arm stick reports identity three.");
        machine.Bus.Write(0x7865, 4);
        machine.Bus.Write(0x788d, 0x10);
        machine.Bus.Write(0x78a6, 0x33);
        catchInputs.SetDirection(3, true);
        Expect(catchInputs.Rotary is not null, "The selected accessory has an encoder.");
        var encoder = catchInputs.Rotary;
        ulong catchCycles = machine.Cycles;
        encoder.Sample(machine, catchCycles);
        Expect(encoder.Position == 0, "Stick contacts settle before the first movement edge.");
        catchCycles += Gpl951xx.FrameCycles * 3;
        for (int step = 0; step < 4; step++)
        {
            encoder.Sample(machine, catchCycles);
            catchCycles += Gpl951xx.TimebaseHz / 120;
        }
        Expect(encoder.Position == 4 && (machine.Bus.Read(0x78a0) & 3) == 3,
            "Pushing a stick drives both quadrature contacts and the firmware's external interrupts.");
        catchInputs.Release();
        encoder.Sample(machine, catchCycles);
        Expect(encoder.Position == 4 && catchInputs.SelectedAccessory == 1,
            "Releasing motion holds the stick's position and preserves the selected tool.");
        catchInputs.SetDirection(3, true);
        for (int step = 0; step < 32; step++)
        {
            catchCycles += Gpl951xx.TimebaseHz / 120;
            encoder.Sample(machine, catchCycles);
        }
        Expect(encoder.Position == 20, "A stick stops at the firmware's twenty-step insertion limit.");
        catchInputs.SetDirection(3, false);
        catchInputs.SetDirection(2, true);
        for (int step = 0; step < 32; step++)
        {
            catchCycles += Gpl951xx.TimebaseHz / 120;
            encoder.Sample(machine, catchCycles);
        }
        Expect(encoder.Position == 0, "Pulling a stick reverses the encoder and stops when withdrawn.");
        catchInputs.SelectAccessory(2);
        Expect((machine.Buttons[0] & 0x18) == 0x10, "The Food stick reports identity one.");
        catchInputs.SelectAccessory(3);
        Expect((machine.Buttons[0] & 0x18) == 8, "The Hand stick reports identity two.");
        catchInputs.SelectAccessory(0);
        catchInputs.SetDirection(2, false);
        catchInputs.SetDirection(3, true);
        encoder.Sample(machine, catchCycles + Gpl951xx.FrameCycles * 4);
        Expect(encoder.Position == 0 && encoder.Direction == 0 && (machine.Buttons[0] & 0x18) == 0x18,
            "An empty slot releases the identity contacts and cannot generate stick movement.");
        Console.WriteLine("PASS: motion gestures, board switching, crank and sliding-tool encoder contacts.");

        int Pins()
        {
            return (machine.Buttons[4] & 1) | ((machine.Buttons[5] >> 14) & 2);
        }
    }

    private static void Expect([DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition)
        {
            throw new Exception(message);
        }
    }
}
