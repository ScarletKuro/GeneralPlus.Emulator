// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Devices.Tests.Inputs;

public sealed class HandheldControlsTests
{
    [Fact]
    public void HandheldProfilesDriveContactsMicrophoneAndWake()
    {
        var machine = SyntheticMachine.Create(timerInterrupt: true);
        HandheldControls controls = DeviceProfileCatalog.Default.Resolve(new RomImage([]), "punirunes");
        controls.Release(machine);
        Assert.True((machine.Bus.Read(0x7868) & 0x20) == 0, "Finger release uses the inactive low level.");
        controls.SetButton(machine, 1, true);
        Assert.True((machine.Bus.Read(0x7888) & 0x8000) == 0, "Confirm uses port F bit 15.");
        controls.SetButton(machine, 3, true);
        controls.SetDirection(machine, 0, true);
        Assert.True((machine.Bus.Read(0x7868) & 0x3e) == 0x2e, "Finger contact and direction use separate polarities.");
        controls.Release(machine);
        Assert.True((machine.Bus.Read(0x7868) & 0x3e) == 0x1e
            && (machine.Bus.Read(0x7888) & 0xe000) == 0xe000, "Release clears all host inputs.");
        machine.Bus.Write(0x7869, 0);
        machine.Bus.Write(0x786a, 0x40);
        Assert.True((machine.Bus.Read(0x7868) & 0x40) == 0 && machine.Bus.Read(0x7869) == 0,
            "A driven pin reads the output latch, enabling the touch-sensing discharge phase.");
        machine.Bus.Write(0x7869, 0x40);
        machine.Bus.Write(0x786a, 0);
        Assert.True((machine.Bus.Read(0x7868) & 0x40) != 0 && machine.Bus.Read(0x7869) == 0x40,
            "An input pin returns its external level independently of its output latch.");
        machine.Bus.Write(0x788f, 0x8000);
        machine.Bus.Write(0x78aa, 0x8000);
        machine.Bus.Write(0x780d, 0x500a);
        controls.SetButton(machine, 1, true);
        Assert.True(!machine.Sleeping && machine.Bus.Read(0x78ae) == 0x8000,
            "Confirm wakes through port F and records the matching key-change flag.");
        machine.Bus.Write(0x78ae, 0x8000);
        Assert.True(machine.Bus.Read(0x78ae) == 0, "Port F key-change flags acknowledge by writing one.");
        Assert.True(DeviceProfileCatalog.Default.Resolve(new RomImage([]), "punirunes") == controls
            && DeviceProfileCatalog.Default.Resolve(new RomImage([]), "auto") == DeviceProfileCatalog.Default.Resolve(new RomImage([]), "chiikawa"), "Manual selection and unknown-ROM fallback work.");
        controls = DeviceProfileCatalog.Default.Resolve(new RomImage([]), "chiikawa");
        controls.ConfigureHardware(machine);
        ushort released = machine.Buttons[1];
        controls.SetButton(machine, 3, true);
        Assert.True(controls.ButtonCount == 3 && machine.Buttons[1] == released,
            "The board exposes its three physical buttons without a fictional fourth GPIO contact.");
        controls = DeviceProfileCatalog.Default.Resolve(new RomImage([]), "monster-ball");
        var inputs = new DeviceInputs(machine, controls);
        controls.Release(machine);
        Assert.True((machine.Buttons[0] & 15) == 0, "At idle no button is pressed and the lid is open.");
        inputs.Apply(new InputCommand(InputActions.SelectorSelect, 1));
        controls.Release(machine);
        Assert.True((machine.Buttons[0] & 15) == 8, "A closed lid stays closed when everything held is released.");
        inputs.Apply(new InputCommand("button.A", 1));
        Assert.True((machine.Buttons[0] & 15) == 9 && inputs.SelectedAccessory == 1, "Only its own button springs the lid open.");
        inputs.Apply(new InputCommand("button.B", 1));
        Assert.True((machine.Buttons[0] & 15) == 3 && inputs.SelectedAccessory == 0, "Confirm springs the lid open.");
        inputs.Apply(new InputCommand(InputActions.SelectorSelect, 1));
        Assert.True((machine.Buttons[0] & 15) == 11, "Holding the button does not keep the lid from closing.");
        inputs.Apply(new InputCommand(InputActions.SelectorSelect, 0));
        controls.Release(machine);
        controls.SetButton(machine, 0, true);
        controls.SetButton(machine, 1, true);
        Assert.True((machine.Buttons[0] & 15) == 3, "Left/confirm use active-high A0/A1.");
        controls.Release(machine);
        machine.Bus.Write(0x7867, 2);
        machine.Bus.Write(0x78a7, 2);
        machine.Bus.Write(0x780d, 0x500a);
        controls.SetButton(machine, 1, true);
        Assert.True(!machine.Sleeping && (machine.Bus.Read(0x78ab) & 2) != 0,
            "An active-high confirm edge wakes through the low A/B key flags.");
        // The firmware selects signed microphone data (C_MICADC_SignData).
        machine.Bus.Write(0x79b0, 0x1000);
        machine.MicrophoneSample = -30000;
        Assert.True(machine.Bus.Read(0x79b4) == unchecked((ushort)-30000),
            "The microphone ADC exposes the external signed input sample.");
        machine.MicrophoneSample = 0;
        Assert.True(machine.Bus.Read(0x79b4) == 0, "Microphone release supplies silence.");
        controls = DeviceProfileCatalog.Default.Resolve(new RomImage([]), "kenshi-no-michi");
        Assert.True(controls == DeviceProfileCatalog.Default.Resolve(new RomImage([]), "kenshi-no-michi"),
            "Sword controls can be selected independently of ROM detection.");
        machine.Bus.Write(0x7809, 0x4000);
        controls.SetButton(machine, 1, true);
        controls.SetButton(machine, 0, true);
        controls.SetButton(machine, 2, true);
        Assert.True(machine.PowerKeyPressed && (machine.Bus.Read(0x7888) & 0x4000) == 0
            && (machine.Bus.Read(0x7860) & 6) == 0,
            "Confirm drives the dedicated power key and F14; side keys drive A1/A2.");
        controls.Release(machine);
        Assert.True(!machine.PowerKeyPressed && (machine.Bus.Read(0x7888) & 0x4000) != 0
            && (machine.Bus.Read(0x7860) & 6) == 6,
            "Release clears all host button and power inputs.");
    }

    [Fact]
    public void ArcadeProfilesConfigureDisplayFlashAndButtonContacts()
    {
        var machine = SyntheticMachine.Create(timerInterrupt: true);
        HandheldControls controls;
        foreach (string profile in new[] { "arcade-dig-dug", "arcade-galaga", "arcade-pac-man",
            "arcade-ms-pac-man", "arcade-spy-hunter", "arcade-tetris", "arcade-fix-it-felix", "carmen-sandiego" })
        {
            controls = DeviceProfileCatalog.Default.Resolve(new RomImage([]), profile);
            controls.ConfigureHardware(machine);
            Assert.True(machine.Buttons[2] == 0x1000 && machine.UsesExternalLcd == (profile == "arcade-tetris"),
                "Arcade boards configure their display controller and inactive demonstration strap.");
            Assert.True(machine.Bus.Flash.ManufacturerId == 0xc8 && machine.Bus.Flash.MemoryType == 0x40,
                "Arcade profiles configure the attached serial flash chip.");
            controls.SetButton(machine, controls.ButtonIndex("B"), true);
            controls.SetDirection(machine, 0, true);
            Assert.True(machine.Buttons[2] == 0x1022, "Start and left are independent active-high board inputs.");
            controls.Release(machine);
            Assert.True(machine.Buttons[2] == 0x1000, "Releasing arcade input preserves the board strap.");
        }
        controls = DeviceProfileCatalog.Default.Resolve(new RomImage([]), "arcade-tetris");
        controls.ConfigureHardware(machine);
        controls.SetButton(machine, controls.ButtonIndex("A"), true);
        controls.SetButton(machine, controls.ButtonIndex("C"), true);
        Assert.True(machine.Buttons[2] == 0x7000,
            "Rotation buttons drive C13/C14, leaving the firmware's C3 output alone.");
        controls = DeviceProfileCatalog.Default.Resolve(new RomImage([]), "arcade-spy-hunter");
        controls.ConfigureHardware(machine);
        Assert.True(controls.ButtonIndex("A") == -1,
            "The board has no extra action on the unused C13 contact.");
        controls.SetButton(machine, controls.ButtonIndex("C"), true);
        Assert.True(machine.Buttons[2] == 0x5000,
            "The Fire button drives C14 without asserting C13 or C3.");
        controls = DeviceProfileCatalog.Default.Resolve(new RomImage([]), "carmen-sandiego");
        controls.ConfigureHardware(machine);
        controls.SetButton(machine, controls.ButtonIndex("A"), true);
        controls.SetButton(machine, controls.ButtonIndex("C"), true);
        Assert.True(machine.Buttons[2] == 0x7000,
            "Back and Menu buttons use C13/C14; its firmware ignores C3.");
        controls.Release(machine);
        controls = DeviceProfileCatalog.Default.Resolve(new RomImage([]), "arcade-fix-it-felix");
        controls.ConfigureHardware(machine);
        controls.SetButton(machine, controls.ButtonIndex("A"), true);
        Assert.True(machine.Buttons[2] == 0x1008, "The action button uses C3.");
        controls.Release(machine);
        Assert.True(DeviceProfileCatalog.Default.Resolve(new RomImage([]), "arcade-dig-dug").ButtonCount == 2
            && DeviceProfileCatalog.Default.Resolve(new RomImage([]), "arcade-galaga").ButtonCount == 2
            && DeviceProfileCatalog.Default.Resolve(new RomImage([]), "arcade-spy-hunter").ButtonCount == 2
            && DeviceProfileCatalog.Default.Resolve(new RomImage([]), "arcade-fix-it-felix").ButtonCount == 2
            && DeviceProfileCatalog.Default.Resolve(new RomImage([]), "carmen-sandiego").ButtonCount == 3
            && DeviceProfileCatalog.Default.Resolve(new RomImage([]), "arcade-pac-man").ButtonCount == 1
            && DeviceProfileCatalog.Default.Resolve(new RomImage([]), "arcade-ms-pac-man").ButtonCount == 1,
            "Arcade profiles expose game buttons instead of copied unused action contacts.");
    }
}
