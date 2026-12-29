// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Machine;
using Xunit;

namespace GeneralPlus.Devices.Tests.Inputs;

/// <summary>A device played both ways up: port A 1 and 2 are the side buttons, A 3 the hard one and B 2 its finger contact.</summary>
public sealed class FlipInputTests
{
    private readonly Gpl951xx _machine = TestMachine.Create("punirunes-punistarz");
    private readonly DeviceInputs _inputs;

    public FlipInputTests()
    {
        _inputs = new DeviceInputs(_machine, TestMachine.Controls("punirunes-punistarz"));
    }

    [Fact]
    public void TurningOverReleasesTheButtonsAndSwapsTheSides()
    {
        _inputs.SetButton(0, true);
        Assert.Equal(1 << 1, _machine.Buttons[0] & 0xe);
        _inputs.Flip(true);
        Assert.Equal(0, _machine.Buttons[0] & 0xe);
        _inputs.SetButton(0, true);
        Assert.Equal(1 << 2, _machine.Buttons[0] & 0xe);
        _inputs.SetDirection(0, true);
        Assert.Equal(0, _machine.Buttons[1] & 0xf6);
    }

    [Fact]
    public void TheFingerArrivesBeforeItPressesAndStaysForTheNextPress()
    {
        _inputs.Flip(true);
        _inputs.SetFingerContact(true);
        _inputs.SetFingerContact(false);
        _inputs.SetFingerContact(true);
        Assert.Equal((true, false), HardButton());
        Run(frames: 9);
        Assert.Equal((true, true), HardButton());
        _inputs.SetFingerContact(false);
        Run(frames: 10);
        Assert.Equal((true, false), HardButton());
        _inputs.SetFingerContact(true);
        Assert.Equal((true, true), HardButton());
        _inputs.SetFingerContact(false);
        Run(frames: 45);
        Assert.Equal((false, false), HardButton());
        Assert.Null(_machine.SampleInputs);
    }

    [Fact]
    public void AShortTapStillPressesOnceTheFingerHasArrived()
    {
        _inputs.Flip(true);
        _inputs.SetFingerContact(true);
        Run(frames: 3);
        _inputs.SetFingerContact(false);
        Run(frames: 5);
        Assert.Equal((true, true), HardButton());
        Run(frames: 4);
        Assert.Equal((true, false), HardButton());
    }

    [Fact]
    public void GravityFollowsTheLeanAndTheWayUp()
    {
        MotionSensor? sensor = _machine.MotionSensor;
        Assert.NotNull(sensor);
        sensor.WriteRegister(0x11, 0);
        Run(frames: 1);
        Assert.Equal((0, 0x4000), (Sample(0), Sample(1)));
        // At rest nothing interrupts compiled code.
        Assert.Null(_machine.SampleInputs);
        _inputs.SetTilt(100);
        Run(frames: 15);
        Assert.InRange(Sample(0), 0x2000, 0x3000);
        int right = Sample(0);
        _inputs.Flip(true);
        Run(frames: 30);
        Assert.InRange(Sample(0), -right - 8, -right + 8);
        Assert.True(Sample(1) < -0x3000);
        _inputs.Release();
        Run(frames: 30);
        Assert.Equal((0, -0x4000), (Sample(0), Sample(1)));
        _inputs.ResetHostModels();
        Run(frames: 2);
        Assert.Equal(0x4000, Sample(1));

        int Sample(int axis) => (short)((sensor.ReadRegister((byte)(3 + (axis * 2))) << 8) | sensor.ReadRegister((byte)(2 + (axis * 2))));
    }

    // Switching the device on restarts the machine's time while the settled sensor is not sampled.
    [Fact]
    public void TheFirstMovementAfterAClockRestartCounts()
    {
        MotionSensor? sensor = _machine.MotionSensor;
        Assert.NotNull(sensor);
        sensor.WriteRegister(0x11, 0);
        _inputs.Flip(true);
        Run(frames: 60);
        Assert.Null(_machine.SampleInputs);
        _machine.Reset();
        sensor.WriteRegister(0x11, 0); // The sensor restarts asleep.
        _inputs.SetTilt(-100);
        Run(frames: 2);
        // Still upside down: the restart does not turn it again.
        Assert.True((short)((sensor.ReadRegister(5) << 8) | sensor.ReadRegister(4)) < -0x3000);
        Run(frames: 13);
        Assert.InRange((short)((sensor.ReadRegister(3) << 8) | sensor.ReadRegister(2)), 0x2000, 0x3000);
    }

    [Fact]
    public void ThePressAfterAClockRestartCounts()
    {
        _inputs.Flip(true);
        _inputs.SetFingerContact(true);
        Run(frames: 30);
        _inputs.SetFingerContact(false);
        _machine.Reset();
        _inputs.SetFingerContact(true);
        Run(frames: 10);
        Assert.Equal((true, true), HardButton());
    }

    [Fact]
    public void OnlySuchADeviceIsTurnedAndItIsNotThrown()
    {
        Assert.False(_inputs.TryApply(new InputCommand("motion.throw")));
        Assert.False(_inputs.TryApply(new InputCommand("motion.tilt", 101)));
        var other = new DeviceInputs(TestMachine.Create("monster-ball-mecha-nage"), TestMachine.Controls("monster-ball-mecha-nage"));
        Assert.False(other.TryApply(new InputCommand("motion.flip")));
        Assert.False(other.TryApply(new InputCommand("motion.tilt", 10)));
    }

    private (bool Finger, bool Pressed) HardButton() => ((_machine.Buttons[1] & 4) != 0, (_machine.Buttons[0] & 8) != 0);

    private void Run(int frames)
    {
        for (int frame = 0; frame < frames; frame++)
        {
            _machine.RunFrame();
        }
    }
}
