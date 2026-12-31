// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Devices.Tests.Inputs;

public sealed class LeverInputTests
{
    [Fact]
    public void OpposingDirectionsAreNeutralAndReleaseSilencesTheMicrophone()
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
        profile.Validate(ChipFamily.Gpl951xx);
        var machine = SyntheticMachine.Create(timerInterrupt: true);
        var controls = new HandheldControls(profile, ChipFamily.Gpl951xx);
        controls.ConfigureHardware(machine);
        var inputs = new DeviceInputs(machine, controls);
        // Signed microphone data (C_MICADC_SignData): reads return the host sample.
        machine.Bus.Write(0x79b0, 0x1000);
        inputs.SetDirection(0, true);
        Check(0x08);
        inputs.SetMicrophone(true);
        Assert.Equal(30000, machine.Bus.Read(0x79b4));
        Assert.Equal(0x8000, machine.Bus.Read(0x7888) & 0x8000);
        Check(0x08);
        inputs.SetButton(0, true);
        Check(0x08);
        inputs.SetDirection(1, true);
        Check(0x18);
        inputs.SetDirection(0, false);
        Check(0x10);
        inputs.Release();
        Check(0x18);
        Assert.Equal(0, machine.Bus.Read(0x79b4));
        Assert.Equal(0, machine.Bus.Read(0x7888) & 0x8000);

        void Check(int expected)
        {
            Assert.Equal(expected, machine.Bus.Read(0x7868) & 0x18);
        }
    }
}
