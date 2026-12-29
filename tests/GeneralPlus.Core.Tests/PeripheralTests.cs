// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class PeripheralTests
{
    // P_BankSwitch comes out of reset at bank 1, the flash window's base bank: firmware
    // restores the value it finds after each bank switch, and gates audio decoding on 1.
    // Bank 1 maps window addresses straight through; bank 2 adds 2M words.
    [Fact]
    public void BankSwitchResetsToTheWindowsBaseBank()
    {
        var machine = SyntheticMachine.Create();
        machine.Bus.Write(0x7810, 5);

        machine.Reset();

        Assert.Equal(1, machine.Bus.Read(0x7810));
    }

    [Fact]
    public void PowerKeyResetPreservesBoardStrapsAndInactiveInputLevels()
    {
        var machine = SyntheticMachine.Create();
        ushort[] levels = [0xfff0, 0xffff, 0x1000, 0xffff, 0xffff, 0xbfff];
        machine.SetInputDefaults(levels);
        machine.Bus.Write(0x7809, 0x4000);
        machine.Bus.Write(0x7809, 0);

        machine.SetPowerKey(true);

        Assert.True(levels.AsSpan().SequenceEqual(machine.Buttons));
        Assert.True(machine.PowerKeyPressed);
    }

    [Fact]
    public void PhysicalContactDefaultsDoNotCaptureHeldButtons()
    {
        var machine = SyntheticMachine.Create();
        machine.SetButton(0, true, port: 1, firstBit: 1);
        machine.SetInputDefault(0, 3, high: false);
        machine.Reset();
        Assert.Equal(0, machine.Buttons[0] & 8);
        Assert.Equal(2, machine.Buttons[1] & 2);
    }

    [Fact]
    public void InternalAdcChannelsMeasureBandgapAndSupply()
    {
        var machine = SyntheticMachine.Create();
        machine.Bus.Write(0x79a1, 0x46);
        Assert.Equal((ushort)0xccc0, machine.Bus.Read(0x79a2));

        machine.Bus.Write(0x79a1, 0x47);
        Assert.Equal((ushort)0xfff0, machine.Bus.Read(0x79a2));

        machine.SupplyMillivolts = 2400;
        machine.Bus.Write(0x79a1, 0x47);
        Assert.Equal((ushort)0xccc0, machine.Bus.Read(0x79a2));

        machine.Bus.Write(0x7809, 0xc0);
        machine.Bus.Write(0x79a1, 0x47);
        Assert.Equal((ushort)((1200 * 4095 / 1650) << 4), machine.Bus.Read(0x79a2));
    }

    [Fact]
    public void DisplaySyncDrivesOnlyItsInputPinAndRespectsOutputDirection()
    {
        var machine = SyntheticMachine.Create();
        machine.ConfigureDisplaySync(0, 0);
        Assert.Equal((ushort)0xfffe, machine.Bus.Read(0x7860));
        machine.Advance((Gpl951xx.FrameCycles * 9 / 10) + 1);
        Assert.Equal(ushort.MaxValue, machine.Bus.Read(0x7860));

        machine.Bus.Write(0x7862, 1);
        machine.Bus.Write(0x7861, 0);
        Assert.Equal((ushort)0xfffe, machine.Bus.Read(0x7860));
        machine.Reset();
        Assert.Equal((ushort)0xfffe, machine.Bus.Read(0x7860));
        machine.ConfigureDisplaySync();
        Assert.Equal(ushort.MaxValue, machine.Bus.Read(0x7860));
    }

    [Fact]
    public void GpioDataAndBufferWritesShareTheOutputLatch()
    {
        var machine = SyntheticMachine.Create();
        machine.Bus.Write(0x7888, 0x1234);
        Assert.Equal((ushort)0x1234, machine.Bus.Read(0x7889));
        machine.Bus.Write(0x788a, 0xffff);
        Assert.Equal((ushort)0x1234, machine.Bus.Read(0x7888));
        machine.Bus.Write(0x7889, 0x5678);
        Assert.Equal((ushort)0x5678, machine.Bus.Read(0x7888));
        machine.Bus.Write(0x788a, 0);
        Assert.Equal(ushort.MaxValue, machine.Bus.Read(0x7888));
    }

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

        machine.Advance(Gpl951xx.TimebaseHz - 1);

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
    public void AlternateExternalInterruptInputUsesPortE()
    {
        var machine = SyntheticMachine.Create();
        machine.SetButton(0, true, port: 4, firstBit: 0);
        machine.Bus.Write(0x7885, 4);
        machine.Bus.Write(0x78a6, 0x11);
        machine.SetButton(0, false, port: 4, firstBit: 0);
        Assert.Equal(1, machine.Bus.Read(0x78a0) & 1);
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

        Assert.Equal(ticks + (86400 * RealTimeClock.TicksPerSecond), machine.Rtc.Ticks);
        Assert.Equal(cycles, machine.Cycles);
        Assert.Equal(samples, machine.Audio.Count);
        Assert.Equal(0ul, machine.Instructions);
    }
}
