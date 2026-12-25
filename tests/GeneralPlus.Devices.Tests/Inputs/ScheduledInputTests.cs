// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using Xunit;

namespace GeneralPlus.Devices.Tests.Inputs;

public sealed class ScheduledInputTests
{
    private const ulong SampleTicks = Gpl951xx.TimebaseHz / 48000;
    private readonly Gpl951xx _machine = TestMachine.Create("punirunes");
    private readonly DeviceInputs _inputs;

    public ScheduledInputTests()
    {
        _inputs = new DeviceInputs(_machine, TestMachine.Controls("punirunes"));
    }

    [Theory]
    [InlineData(0.01)]
    [InlineData(0.5)]
    [InlineData(0.99)]
    public void APinChangesAtItsPlaceInTheFrame(double position)
    {
        ushort[] released = [.. _machine.Buttons];
        ulong due = _machine.Cycles + (ulong)(Gpl951xx.FrameCycles * position);
        _inputs.ScheduleSlot(0, true, position);
        while (_machine.Buttons.AsSpan().SequenceEqual(released))
        {
            Assert.InRange(_machine.InputsRestUntil, 1ul, due);
            Assert.True(_machine.Cycles <= due + SampleTicks);
            _machine.Advance(SampleTicks);
        }
        Assert.InRange(_machine.Cycles, due, due + SampleTicks);
        Assert.Null(_machine.SampleInputs);
    }

    [Fact]
    public void ChangesTheFrameDidNotReachApplyAtItsEnd()
    {
        ushort[] released = [.. _machine.Buttons];
        _inputs.ScheduleSlot(0, true, 1);
        Assert.Equal(released, _machine.Buttons);
        _inputs.FinishFrame();
        Assert.NotEqual(released, _machine.Buttons);
        Assert.Null(_machine.SampleInputs);
    }

    [Fact]
    public void AChangeAtTheStartKeepsItsOrder()
    {
        ushort[] released = [.. _machine.Buttons];
        _inputs.ScheduleSlot(0, true, 0);
        Assert.NotEqual(released, _machine.Buttons);
        _inputs.ScheduleSlot(0, false, 0.5);
        _inputs.ScheduleSlot(0, true, 0.5);
        _machine.Advance(Gpl951xx.FrameCycles);
        Assert.NotEqual(released, _machine.Buttons);
    }

    [Fact]
    public void ReleasingForgetsScheduledChanges()
    {
        ushort[] released = [.. _machine.Buttons];
        _inputs.ScheduleSlot(0, true, 0.5);
        _inputs.Release();
        _machine.Advance(Gpl951xx.FrameCycles);
        _inputs.FinishFrame();
        Assert.Equal(released, _machine.Buttons);
    }

    [Fact]
    public void ThePowerKeyRestartsASleepingMachineOnlyAfterTheFrame()
    {
        Gpl951xx machine = TestMachine.Create("punirunes-sanrio");
        var inputs = new DeviceInputs(machine, TestMachine.Controls("punirunes-sanrio"));
        machine.Bus.Write(0x7809, 0x4000);
        machine.Bus.Write(0x7809, 0);
        Assert.True(machine.Sleeping);
        inputs.ScheduleSlot(1, true, 0.5);
        machine.RunFrame();
        Assert.True(machine.Sleeping);
        Assert.InRange(machine.Cycles, Gpl951xx.FrameCycles, ulong.MaxValue);
        inputs.FinishFrame();
        Assert.False(machine.Sleeping);
        Assert.True(machine.PowerKeyPressed);
    }
}
