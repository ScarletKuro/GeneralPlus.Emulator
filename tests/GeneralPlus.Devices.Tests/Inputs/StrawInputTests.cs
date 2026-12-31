// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Devices.Tests.Inputs;

public sealed class StrawInputTests
{
    private const int Left = 0x02;
    private const int Right = 0x04;
    private const int Push = 0x10;

    private static DeviceProfile Board(Dictionary<string, InputSignal[]>? directions = null)
    {
        return new DeviceProfile
        {
            Id = "straw-board",
            Name = "Straw board",
            Buttons = new() { ["A"] = [new InputSignal { Port = "B", Bit = 5, ActiveLow = true }] },
            Directions = directions ?? [],
            Straw = new StrawProfile
            {
                Left = [new InputSignal { Port = "B", Bit = 1, ActiveLow = false }],
                Right = [new InputSignal { Port = "B", Bit = 2, ActiveLow = false }],
                Push = [new InputSignal { Port = "B", Bit = 4, ActiveLow = true }]
            }
        };
    }

    private static (Gpl951xx Machine, DeviceInputs Inputs) Create()
    {
        DeviceProfile profile = Board();
        profile.Validate(ChipFamily.Gpl951xx);
        Gpl951xx machine = SyntheticMachine.Create(timerInterrupt: true);
        var controls = new HandheldControls(profile, ChipFamily.Gpl951xx);
        controls.ConfigureHardware(machine);
        return (machine, new DeviceInputs(machine, controls));
    }

    private static int Contacts(Gpl951xx machine) => (machine.Buttons[1] & (Left | Right | Push)) ^ Push;

    /// <summary>The contacts at every change over some frames, each with the frames it lasted.</summary>
    private static List<int> Positions(Gpl951xx machine, int frames)
    {
        var positions = new List<int> { Contacts(machine) };
        for (int frame = 0; frame < frames; frame++)
        {
            machine.RunFrame();
            if (Contacts(machine) != positions[^1])
            {
                positions.Add(Contacts(machine));
            }
        }
        return positions;
    }

    [Fact]
    public void ChangingSidesCrossesTheMiddle()
    {
        (Gpl951xx machine, DeviceInputs inputs) = Create();
        inputs.SetDirection(0, true);
        Assert.Equal(Left, Contacts(machine));
        inputs.SetDirection(1, true);
        Assert.Equal([Left, 0, Right], Positions(machine, 20));
        // The side still held takes over again.
        inputs.SetDirection(1, false);
        Assert.Equal([0, Left], Positions(machine, 20));
        Assert.Null(machine.SampleInputs);
    }

    [Fact]
    public void AQuickStirIsShownWholeAndFastStirringEndsWithThePlayer()
    {
        (Gpl951xx machine, DeviceInputs inputs) = Create();
        inputs.SetDirection(0, true);
        inputs.SetDirection(0, false);
        Assert.Equal([Left, 0], Positions(machine, 20));
        for (int stir = 0; stir < 20; stir++)
        {
            inputs.SetDirection(stir % 2, true);
            inputs.SetDirection(stir % 2, false);
        }
        Assert.True(Positions(machine, 40).Count <= 6);
        Assert.Equal(0, Contacts(machine));
    }

    [Fact]
    public void PushingIsIndependentOfStirringAndReleaseLetsGoOfAll()
    {
        (Gpl951xx machine, DeviceInputs inputs) = Create();
        inputs.SetDirection(3, true);
        inputs.SetDirection(1, true);
        Assert.Equal(Push | Right, Contacts(machine));
        inputs.SetDirection(0, true);
        inputs.Release();
        Assert.Equal([0], Positions(machine, 20));
        Assert.Null(machine.SampleInputs);
    }

    [Fact]
    public void AStrawHasNoUpwardDirectionAndReplacesTheJoystick()
    {
        var controls = new HandheldControls(Board(), ChipFamily.Gpl951xx);
        Assert.Equal([true, true, false, true], Enumerable.Range(0, 4).Select(controls.HasDirection));
        DeviceProfile both = Board(new() { ["left"] = [new InputSignal { Port = "B", Bit = 7, ActiveLow = true }] });
        Assert.Throws<InvalidDataException>(() => both.Validate(ChipFamily.Gpl951xx));
    }
}
