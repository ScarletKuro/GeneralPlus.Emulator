// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class PeripheralTests
{
    [Fact]
    public void DmaWaitsForEnableThenCopiesWordsAndRecordsCompletion()
    {
        var machine = SyntheticMachine.Create();
        machine.Bus.Write(0x100, 0x1234);
        machine.Bus.Write(0x101, 0xabcd);
        machine.Bus.Write(0x7a81, 0x100);
        machine.Bus.Write(0x7a82, 0x200);
        machine.Bus.Write(0x7a83, 2);
        Assert.Equal((ushort)0, machine.Bus.Read(0x200));

        machine.Bus.Write(0x7a80, 1);

        Assert.Equal((ushort)0x1234, machine.Bus.Read(0x200));
        Assert.Equal((ushort)0xabcd, machine.Bus.Read(0x201));
        Assert.Equal((ushort)0, machine.Bus.Read(0x7a81));
        Assert.Equal((ushort)0, machine.Bus.Read(0x7a83));
        Assert.Equal((ushort)1, machine.Bus.Read(0x7abf));
    }

    [Fact]
    public void DmaCompletionIsWriteOneToClear()
    {
        var machine = SyntheticMachine.Create();
        machine.Bus.Write(0x7a81, 0x100);
        machine.Bus.Write(0x7a82, 0x200);
        machine.Bus.Write(0x7a83, 1);
        machine.Bus.Write(0x7a80, 1);

        machine.Bus.Write(0x7abf, 1);

        Assert.Equal((ushort)0, machine.Bus.Read(0x7abf));
    }

    [Fact]
    public void TimerExpiryAssertsInterruptAndAcknowledgementClearsIt()
    {
        var machine = SyntheticMachine.Create();
        machine.Bus.Write(0x7a24, 0xfffe);
        machine.Bus.Write(0x7a20, 0x6060);

        machine.Advance(4);

        Assert.NotEqual(0, machine.Bus.Read(0x7a20) & 0x8000);
        Assert.NotEqual(0u, machine.Cpu.State.PendingInterrupts & (1 << 5));
        machine.Bus.Write(0x7a20, 0xe060);
        Assert.Equal(0u, machine.Cpu.State.PendingInterrupts & (1 << 5));
    }

    [Fact]
    public void TimebaseInterruptWaitsForItsExactBoundary()
    {
        var machine = SyntheticMachine.Create();
        machine.Bus.Write(0x78b0, 0xe001);

        machine.Advance(Gpl951xx.ClockHz - 1);

        Assert.Equal(0, machine.Bus.Read(0x78b0) & 0x8000);
        machine.Advance(1);
        Assert.NotEqual(0u, machine.Cpu.State.PendingInterrupts & (1 << 8));
        machine.Bus.Write(0x78b0, 0xe001);
        Assert.Equal(0u, machine.Cpu.State.PendingInterrupts & (1 << 8));
    }

    [Fact]
    public void AdcReturnsSelectedInputAndSetsReadyFlags()
    {
        var machine = SyntheticMachine.Create();
        machine.Adc[5] = 0x8a00;

        machine.Bus.Write(0x79a1, 0x45);

        Assert.Equal((ushort)0x8a00, machine.Bus.Read(0x79a2));
        Assert.Equal(0x8080, machine.Bus.Read(0x79a1) & 0x8080);
    }

    [Fact]
    public void GpioButtonChangesOnlyTheSelectedPin()
    {
        var machine = SyntheticMachine.Create();

        machine.SetButton(0, true, port: 5, firstBit: 13);

        Assert.Equal((ushort)0xdfff, machine.Buttons[5]);
        Assert.Equal(ushort.MaxValue, machine.Buttons[0]);
        machine.SetButton(0, false, port: 5, firstBit: 13);
        Assert.Equal(ushort.MaxValue, machine.Buttons[5]);
    }

    [Fact]
    public void ExternalRisingEdgeAssertsInterruptAndAcknowledges()
    {
        var machine = SyntheticMachine.Create();
        machine.SetButton(0, true, port: 0, firstBit: 0);
        machine.Bus.Write(0x7865, 4);
        machine.Bus.Write(0x78a6, 0x33);

        machine.SetButton(0, false, port: 0, firstBit: 0);

        Assert.Equal(1, machine.Bus.Read(0x78a0) & 3);
        Assert.NotEqual(0u, machine.Cpu.State.PendingInterrupts & (1 << 3));
        machine.Bus.Write(0x78a0, 1);
        Assert.Equal(0u, machine.Cpu.State.PendingInterrupts & (1 << 3));
    }

    [Fact]
    public void SleepingMachineAdvancesPeripheralsWithoutExecutingCpu()
    {
        var machine = SyntheticMachine.Create();
        machine.Bus.Write(0x780d, 0x500a);

        machine.RunFrame();

        Assert.True(machine.Sleeping);
        Assert.Equal(0ul, machine.Instructions);
        Assert.Equal(Gpl951xx.FrameCycles, machine.Cycles);
        Assert.True(machine.Rtc.Ticks > 0);
    }

    [Fact]
    public void FrameBoundaryCarriesInstructionOvershootWithoutDrift()
    {
        var machine = SyntheticMachine.Create(overshoot: true);

        machine.RunFrame();

        Assert.Equal(Gpl951xx.FrameCycles + 2, machine.Cycles);
        machine.RunFrame();
        Assert.Equal(Gpl951xx.FrameCycles * 2, machine.Cycles);
    }

    [Fact]
    public void OfflineAdvancementChangesOnlyRtcClocks()
    {
        var machine = SyntheticMachine.Create();
        machine.Advance(12345);
        ulong cycles = machine.Cycles;
        int samples = machine.Audio.Count;
        ulong ticks = machine.Rtc.Ticks;

        machine.AdvanceRtcSeconds(86400);

        Assert.Equal(ticks + 86400 * RealTimeClock.TicksPerSecond, machine.Rtc.Ticks);
        Assert.Equal(cycles, machine.Cycles);
        Assert.Equal(samples, machine.Audio.Count);
        Assert.Equal(0ul, machine.Instructions);
    }
}
