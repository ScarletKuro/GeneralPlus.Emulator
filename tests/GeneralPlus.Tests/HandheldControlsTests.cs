// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics.CodeAnalysis;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

internal static class HandheldControlsTests
{
    public static void Run()
    {
        var machine = SyntheticMachine.Create();
        HandheldControls controls = DeviceProfileCatalog.Default.Resolve([], "punirunes");
        controls.Release(machine);
        Expect((machine.Bus.Read(0x7868) & 0x20) == 0, "Finger release uses the inactive low level.");
        controls.SetButton(machine, 1, true);
        Expect((machine.Bus.Read(0x7888) & 0x8000) == 0, "Confirm uses port F bit 15.");
        controls.SetButton(machine, 3, true);
        controls.SetDirection(machine, 0, true);
        Expect((machine.Bus.Read(0x7868) & 0x22) == 0x20, "Finger contact and direction use separate polarities.");
        controls.Release(machine);
        Expect((machine.Bus.Read(0x7868) & 0x3e) == 0x1e
            && (machine.Bus.Read(0x7888) & 0xe000) == 0xe000, "Release clears all host inputs.");
        machine.Bus.Write(0x7869, 0);
        machine.Bus.Write(0x786a, 0x40);
        Expect((machine.Bus.Read(0x7868) & 0x40) == 0 && machine.Bus.Read(0x7869) == 0,
            "A driven pin reads the output latch, enabling the touch-sensing discharge phase.");
        machine.Bus.Write(0x7869, 0x40);
        machine.Bus.Write(0x786a, 0);
        Expect((machine.Bus.Read(0x7868) & 0x40) != 0 && machine.Bus.Read(0x7869) == 0x40,
            "An input pin returns its external level independently of its output latch.");
        machine.Bus.Write(0x788f, 0x8000);
        machine.Bus.Write(0x78aa, 0x8000);
        machine.Bus.Write(0x780d, 0x500a);
        controls.SetButton(machine, 1, true);
        Expect(!machine.Sleeping && machine.Bus.Read(0x78ae) == 0x8000,
            "Punirunes confirm wakes through port F and records the matching key-change flag.");
        machine.Bus.Write(0x78ae, 0x8000);
        Expect(machine.Bus.Read(0x78ae) == 0, "Port F key-change flags acknowledge by writing one.");
        Expect(DeviceProfileCatalog.Default.Resolve([], "punirunes") == controls
            && DeviceProfileCatalog.Default.Resolve([], "auto") == DeviceProfileCatalog.Default.Resolve([], "chiikawa"), "Manual selection and unknown-ROM fallback work.");
        controls = DeviceProfileCatalog.Default.Resolve([], "chiikawa");
        controls.ConfigureHardware(machine);
        ushort released = machine.Buttons[1];
        controls.SetButton(machine, 3, true);
        Expect(controls.ButtonCount == 3 && machine.Buttons[1] == released,
            "Chiikawa exposes its three physical buttons without a fictional fourth GPIO contact.");
        controls = DeviceProfileCatalog.Default.Resolve([], "monster-ball");
        controls.Release(machine);
        Expect((machine.Buttons[0] & 15) == 0,
            "Monster Ball releases all three buttons and the lid input at idle.");
        controls.SetButton(machine, 0, true);
        controls.SetButton(machine, 1, true);
        Expect((machine.Buttons[0] & 15) == 3, "Monster Ball left/confirm use active-high A0/A1.");
        controls.Release(machine);
        machine.Bus.Write(0x7867, 2);
        machine.Bus.Write(0x78a7, 2);
        machine.Bus.Write(0x780d, 0x500a);
        controls.SetButton(machine, 1, true);
        Expect(!machine.Sleeping && (machine.Bus.Read(0x78ab) & 2) != 0,
            "An active-high confirm edge wakes through the low A/B key flags.");
        // Monster Ball's firmware selects signed microphone data (C_MICADC_SignData).
        machine.Bus.Write(0x79b0, 0x1000);
        machine.MicrophoneSample = -30000;
        Expect(machine.Bus.Read(0x79b4) == unchecked((ushort)-30000),
            "The microphone ADC exposes the external signed input sample.");
        machine.MicrophoneSample = 0;
        Expect(machine.Bus.Read(0x79b4) == 0, "Microphone release supplies silence.");
        controls = DeviceProfileCatalog.Default.Resolve([], "kenshi-no-michi");
        Expect(controls == DeviceProfileCatalog.Default.Resolve([], "kenshi-no-michi"),
            "Kenshi no Michi controls can be selected independently of ROM detection.");
        machine.Bus.Write(0x7809, 0x4000);
        controls.SetButton(machine, 1, true);
        controls.SetButton(machine, 0, true);
        controls.SetButton(machine, 2, true);
        Expect(machine.PowerKeyPressed && (machine.Bus.Read(0x7888) & 0x4000) == 0
            && (machine.Bus.Read(0x7860) & 6) == 0,
            "Kenshi confirm drives the dedicated power key and F14; side keys drive A1/A2.");
        controls.Release(machine);
        Expect(!machine.PowerKeyPressed && (machine.Bus.Read(0x7888) & 0x4000) != 0
            && (machine.Bus.Read(0x7860) & 6) == 6,
            "Kenshi releases all host button and power inputs.");
        foreach (string profile in new[] { "arcade-dig-dug", "arcade-galaga", "arcade-pac-man",
            "arcade-ms-pac-man", "arcade-spy-hunter", "arcade-tetris", "arcade-fix-it-felix", "carmen-sandiego" })
        {
            controls = DeviceProfileCatalog.Default.Resolve([], profile);
            controls.ConfigureHardware(machine);
            Expect(machine.Buttons[2] == 0x1000 && machine.UsesExternalLcd == (profile == "arcade-tetris"),
                "Arcade boards configure their display controller and inactive demonstration strap.");
            Expect(machine.Bus.Flash.ManufacturerId == 0xc8 && machine.Bus.Flash.MemoryType == 0x40,
                "Arcade profiles configure the attached serial flash chip.");
            controls.SetButton(machine, controls.ButtonIndex("B"), true);
            controls.SetDirection(machine, 0, true);
            Expect(machine.Buttons[2] == 0x1022, "Start and left are independent active-high board inputs.");
            controls.Release(machine);
            Expect(machine.Buttons[2] == 0x1000, "Releasing arcade input preserves the board strap.");
        }
        controls = DeviceProfileCatalog.Default.Resolve([], "arcade-tetris");
        controls.ConfigureHardware(machine);
        controls.SetButton(machine, controls.ButtonIndex("A"), true);
        controls.SetButton(machine, controls.ButtonIndex("C"), true);
        Expect(machine.Buttons[2] == 0x7000,
            "Tetris rotation buttons drive C13/C14, leaving the firmware's C3 output alone.");
        controls = DeviceProfileCatalog.Default.Resolve([], "arcade-spy-hunter");
        controls.ConfigureHardware(machine);
        Expect(controls.ButtonIndex("A") == -1,
            "Spy Hunter has no extra action on the unused C13 contact.");
        controls.SetButton(machine, controls.ButtonIndex("C"), true);
        Expect(machine.Buttons[2] == 0x5000,
            "Spy Hunter's Fire button drives C14 without asserting C13 or C3.");
        controls = DeviceProfileCatalog.Default.Resolve([], "carmen-sandiego");
        controls.ConfigureHardware(machine);
        controls.SetButton(machine, controls.ButtonIndex("A"), true);
        controls.SetButton(machine, controls.ButtonIndex("C"), true);
        Expect(machine.Buttons[2] == 0x7000,
            "Carmen Sandiego's Back and Menu buttons use C13/C14; its firmware ignores C3.");
        controls.Release(machine);
        controls = DeviceProfileCatalog.Default.Resolve([], "arcade-fix-it-felix");
        controls.ConfigureHardware(machine);
        controls.SetButton(machine, controls.ButtonIndex("A"), true);
        Expect(machine.Buttons[2] == 0x1008, "Fix-It Felix's Fix button uses C3, as Dig Dug's action does.");
        controls.Release(machine);
        Expect(DeviceProfileCatalog.Default.Resolve([], "arcade-dig-dug").ButtonCount == 2
            && DeviceProfileCatalog.Default.Resolve([], "arcade-galaga").ButtonCount == 2
            && DeviceProfileCatalog.Default.Resolve([], "arcade-spy-hunter").ButtonCount == 2
            && DeviceProfileCatalog.Default.Resolve([], "arcade-fix-it-felix").ButtonCount == 2
            && DeviceProfileCatalog.Default.Resolve([], "carmen-sandiego").ButtonCount == 3
            && DeviceProfileCatalog.Default.Resolve([], "arcade-pac-man").ButtonCount == 1
            && DeviceProfileCatalog.Default.Resolve([], "arcade-ms-pac-man").ButtonCount == 1,
            "Arcade profiles expose game buttons instead of copied unused action contacts.");
        Console.WriteLine("PASS: handheld and arcade input, board configuration, microphone and wake checks.");
    }

    private static void Expect([DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition)
        {
            throw new Exception(message);
        }
    }
}
