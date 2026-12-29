// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl162;
using Xunit;

namespace GeneralPlus.Devices.Tests.Inputs;

public sealed class TrainLeverTests
{
    [Fact]
    public void HandlesStayInTheirNotchesAndButtonsWorkAlongsideThem()
    {
        HandheldControls controls = TestMachine.Controls("plarail-shinkansen-plus");
        Gpl162xx chip = TestMachine.CreateGpl162xx(controls);
        var inputs = new DeviceInputs(chip, controls);
        Assert.Equal(0xfc00, chip.ReadPins(1) & 0xfc00);
        inputs.Apply(new InputCommand(InputActions.Power, 1));
        inputs.Apply(new InputCommand(InputActions.Brake, 2));
        inputs.SetButton(2, true);
        Assert.Equal(0xa800, chip.ReadPins(1) & 0xfc00);
        inputs.Release();
        Assert.Equal(0xac00, chip.ReadPins(1) & 0xfc00);
        inputs.SetLever(InputActions.Power, 2);
        inputs.SetLever(InputActions.Brake, 1);
        Assert.Equal(0x5c00, chip.ReadPins(1) & 0xfc00);
        Assert.Throws<ArgumentException>(() => inputs.SetLever(InputActions.Brake, 3));
        inputs.ResetHostModels();
        Assert.Equal(0xfc00, chip.ReadPins(1) & 0xfc00);
    }
}
