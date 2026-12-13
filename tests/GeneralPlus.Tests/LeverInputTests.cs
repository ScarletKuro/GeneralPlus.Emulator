// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

internal static class LeverInputTests
{
    public static void Run()
    {
        var profile = new DeviceProfile
        {
            Id = "lever-board",
            Name = "Lever board",
            Buttons = new() { ["A"] = [new InputSignal { Port = "B", Bit = 5, ActiveLow = true }] },
            Microphone = new MicrophoneProfile
            {
                Level = 30000,
                Signals = [new InputSignal { Port = "F", Bit = 15, ActiveLow = false }]
            },
            Lever = new LeverProfile
            {
                Left = [new InputSignal { Port = "B", Bit = 4, ActiveLow = true }],
                Right = [new InputSignal { Port = "B", Bit = 3, ActiveLow = true }]
            }
        };
        profile.Validate();
        var machine = TimingDifferentialTests.CreateMachine();
        var controls = new HandheldControls(profile);
        controls.ConfigureHardware(machine);
        var inputs = new DeviceInputs(machine, controls);
        // Signed microphone data (C_MICADC_SignData): reads return the host sample.
        machine.Bus.Write(0x79b0, 0x1000);
        inputs.SetDirection(0, true);
        Check(0x08);
        inputs.SetMicrophone(true);
        if (machine.Bus.Read(0x79b4) != 30000 || (machine.Bus.Read(0x7888) & 0x8000) == 0)
        {
            throw new Exception("Microphone input did not coexist with the held lever.");
        }
        Check(0x08);
        inputs.SetButton(0, true);
        Check(0x08);
        inputs.SetDirection(1, true);
        Check(0x18);
        inputs.SetDirection(0, false);
        Check(0x10);
        inputs.Release();
        Check(0x18);
        if (machine.Bus.Read(0x79b4) != 0 || (machine.Bus.Read(0x7888) & 0x8000) != 0)
        {
            throw new Exception("Releasing inputs did not silence the microphone.");
        }
        Console.WriteLine("PASS: held lever contacts, opposite-direction neutral and release.");

        void Check(int expected)
        {
            if ((machine.Bus.Read(0x7868) & 0x18) != expected)
            {
                throw new Exception("Lever contacts did not preserve the held/neutral state.");
            }
        }
    }
}
