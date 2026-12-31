// SPDX-License-Identifier: GPL-2.0-or-later
using Xunit;

namespace GeneralPlus.Devices.Tests.Inputs;

public sealed class FootMatInputTests
{
    private const ulong Unit = 96_000_000 / 30;
    private const ulong Tick = 96_000_000 / 48000;
    private const int Standing = 0x0f0;
    private const int LeftFoot = 0x030;
    private const int RightFoot = 0x0c0;

    private readonly PinsMachine _pins = new();
    private readonly DeviceInputs _inputs;
    private ulong _time;

    public FootMatInputTests()
    {
        _pins.Buttons.AsSpan().Fill(0xffff);
        _inputs = new DeviceInputs(_pins, TestMachine.Controls("fun-2-learn-smart-fit-park"));
    }

    private int Pads => ~_pins.Buttons[0] & 0xfff;

    private bool HomePressed => (_pins.Buttons[2] & 0x100) == 0;

    /// <summary>The contacts under the feet, in the order they change, with how long each lasted in thirtieths of a second.</summary>
    private List<(int Pads, int Units)> Watch(double seconds)
    {
        var steps = new List<(int Pads, int Units)>();
        int pads = Pads;
        ulong changed = _time;
        for (ulong end = _time + (ulong)(seconds * 96_000_000); _time < end; _time += Tick)
        {
            ulong rest = _pins.InputsRestUntil;
            _pins.SampleInputs?.Invoke(_time);
            if (Pads != pads)
            {
                Assert.True(_time >= rest, "The mat changes no earlier than it said.");
                steps.Add((pads, (int)((_time - changed + (Unit / 2)) / Unit)));
                pads = Pads;
                changed = _time;
            }
        }
        steps.Add((pads, -1));
        return steps;
    }

    [Fact]
    public void ThePlayerStandsInTheMiddle()
    {
        Assert.Equal(Standing, Pads);
        Assert.False(HomePressed);
        Assert.Null(_pins.SampleInputs);
    }

    [Fact]
    public void AJumpLeavesTheMatOnce()
    {
        _inputs.Apply(new InputCommand(InputActions.MatJump));
        Assert.Equal([(Standing, 0), (0, 8), (Standing, -1)], Watch(2));
        Assert.Null(_pins.SampleInputs);
    }

    [Theory]
    [InlineData(0, 0x03c, LeftFoot)]
    [InlineData(1, 0x3c0, RightFoot)]
    public void ASideJumpLandsBesideAndShufflesBack(int direction, int landing, int firstBack)
    {
        _inputs.SetDirection(direction, true);
        _inputs.SetDirection(direction, true);
        Assert.Equal([(Standing, 0), (0, 8), (landing, 10), (firstBack, 4), (Standing, -1)], Watch(3));
        _inputs.SetDirection(direction, false);
        Assert.Equal([(Standing, -1)], Watch(1));
    }

    [Theory]
    [InlineData(2, 4)]
    [InlineData(3, 8)]
    public void RunningAndWalkingAlternateTheFeetWhileHeld(int direction, int units)
    {
        _inputs.SetDirection(direction, true);
        List<(int Pads, int Units)> steps = Watch(2);
        Assert.Equal(Standing, steps[0].Pads);
        for (int step = 1; step < steps.Count - 1; step++)
        {
            Assert.Equal((step % 2 != 0 ? LeftFoot : RightFoot, units), steps[step]);
        }
        Assert.InRange(steps.Count, 60 / units, (60 / units) + 2);

        _inputs.SetDirection(direction, false);
        _ = Watch(0.5);
        Assert.Equal(Standing, Pads);
        Assert.Null(_pins.SampleInputs);
    }

    [Fact]
    public void AJumpInterruptsRunningAndTheRunGoesOn()
    {
        _inputs.SetDirection(2, true);
        _ = Watch(1);
        _inputs.Apply(new InputCommand(InputActions.MatJump));
        List<(int Pads, int Units)> steps = Watch(2);
        int jump = steps.IndexOf((0, 8));
        Assert.True(jump >= 0);
        Assert.Equal((Standing, 10), steps[jump + 1]);
        Assert.True(steps.Count > jump + 8);
    }

    [Fact]
    public void TheHomeKeyIsPressedForAMomentAlsoWhileStanding()
    {
        _inputs.Apply(new InputCommand(InputActions.MatHome));
        Assert.True(HomePressed);
        _ = Watch(0.1);
        Assert.True(HomePressed);
        _ = Watch(0.1);
        Assert.False(HomePressed);
        Assert.Equal(Standing, Pads);
        Assert.Null(_pins.SampleInputs);
    }

    [Fact]
    public void ReleasingPutsBothFeetDown()
    {
        _inputs.SetDirection(2, true);
        _inputs.Apply(new InputCommand(InputActions.MatHome));
        _ = Watch(0.05);
        _inputs.Release();
        Assert.Equal(Standing, Pads);
        Assert.False(HomePressed);
        Assert.Null(_pins.SampleInputs);
    }

    [Fact]
    public void EveryRunStartsWithTheSameFoot()
    {
        for (int start = 0; start < 3; start++)
        {
            _inputs.SetDirection(2, true);
            Assert.Equal(LeftFoot, Watch(0.05)[1].Pads);
            _inputs.ResetHostModels();
        }
    }

    [Fact]
    public void ASnapshotContinuesTheMovement()
    {
        _inputs.SetDirection(0, true);
        _ = Watch(0.4);
        var copy = new PinsMachine();
        _pins.Buttons.CopyTo(copy.Buttons, 0);
        _ = _inputs.Capture().Resume(copy);
        for (ulong end = _time + 96_000_000; _time < end; _time += Tick)
        {
            _pins.SampleInputs?.Invoke(_time);
            copy.SampleInputs?.Invoke(_time);
            Assert.Equal(_pins.Buttons, copy.Buttons);
        }
        Assert.Equal(Standing, Pads);
    }

    [Fact]
    public void OnlyAMatTakesItsActions()
    {
        HandheldControls other = TestMachine.Controls("behero");
        var inputs = new DeviceInputs(new PinsMachine(), other);
        Assert.Throws<ArgumentException>(() => inputs.Apply(new InputCommand(InputActions.MatJump)));
        Assert.Throws<ArgumentException>(() => inputs.Apply(new InputCommand(InputActions.MatHome)));
    }
}
