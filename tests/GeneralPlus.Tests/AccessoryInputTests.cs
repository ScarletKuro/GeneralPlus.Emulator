// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

internal static class AccessoryInputTests
{
    public static void Run()
    {
        var machine = TimingDifferentialTests.CreateMachine();
        HandheldControls controls = DeviceProfileCatalog.Default.Resolve([], "monster-ball-mecha-nage");
        controls.ConfigureHardware(machine);
        Expect(machine.MotionSensor is not null && (machine.Buttons[0] & 15) == 0,
            "The motion board connects its sensor and supplies inactive button levels.");
        var motion = new MotionInput();
        motion.Sample(machine, 0);
        Expect(machine.MotionSensor!.ReadRegister(5) == 0x40,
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
        var rotary = new RotaryInput(controls.Definition.Rotary!);
        rotary.Sample(machine, 0);
        int previous = Pins();
        var phases = new HashSet<int> { previous };
        rotary.Direction = 1;
        for (int step = 0; step < 4; step++)
        {
            rotary.Sample(machine, (ulong)step * Gpl951xx.TimebaseHz / 120);
            int current = Pins();
            Expect((current ^ previous) is 1 or 2, "Every quadrature transition changes exactly one contact.");
            phases.Add(current);
            previous = current;
        }
        Expect(phases.Count == 4, "Turning the crank traverses all four contact phases.");
        rotary.Direction = 0;
        rotary.Sample(machine, Gpl951xx.TimebaseHz);
        Expect(Pins() == previous, "Stopping the crank preserves its physical contact position.");
        Console.WriteLine("PASS: motion gestures, board switching and rotary encoder contacts.");

        int Pins()
        {
            return (machine.Buttons[4] & 1) | ((machine.Buttons[5] >> 14) & 2);
        }
    }

    private static void Expect(bool condition, string message)
    {
        if (!condition)
        {
            throw new Exception(message);
        }
    }
}
