// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl951;

public sealed partial class TimingTests
{
    [Fact]
    public void OnlyConfiguredEdgesWakeStandby()
    {
        Gpl951xx machine = SyntheticMachine.Create(timerInterrupt: true);
        machine.Bus.Write(0x786f, 0x0e);
        machine.Bus.Write(0x78a7, 0x0e00);
        machine.Bus.Write(0x780d, 0x500a);
        uint pc = machine.Cpu.ProgramCounter;
        machine.RunFrame();
        Assert.True(machine.Sleeping && machine.Cpu.ProgramCounter == pc && machine.Instructions == 0,
            "Standby suspends CPU execution.");
        Assert.True(machine.Cycles == Gpl951xx.FrameCycles && machine.Audio.Count == 3200,
            "Standby retains frame and 48 kHz stereo sample clocks.");
        machine.SetButton(0, true, 0, 0);
        Assert.True(machine.Sleeping, "Unconfigured GPIO does not wake standby.");
        machine.SetButton(1, true);
        Assert.True(!machine.Sleeping && (machine.Bus.Read(0x78ab) & 0x400) != 0,
            "Enabled center-button edge wakes standby and records its key flag.");
        machine.RunFrame();
        Assert.True(machine.Instructions > 0 && machine.Cpu.ProgramCounter == pc,
            "Wake resumes the suspended synthetic program.");
        machine.Bus.Write(0x78ab, 0x400);
        machine.SetButton(1, true);
        Assert.True((machine.Bus.Read(0x78ab) & 0x400) == 0, "Holding a button does not create another edge.");
        machine.SetButton(1, false);
        machine.SetButton(1, true);
        Assert.True((machine.Bus.Read(0x78ab) & 0x400) != 0, "Release then press creates a new edge.");
    }

    [Fact]
    public void AlarmResumesExecutionWithinTheSleepingFrame()
    {
        var machine = SyntheticMachine.Create(timerInterrupt: true);
        WriteRtc(machine, 0x50, 6);
        WriteRtc(machine, 0x20, 16);
        machine.Bus.Write(0x780d, 0x500a);
        machine.RunFrame();
        Assert.True(!machine.Sleeping && machine.Instructions == 394000,
            "An alarm inside a sleeping frame resumes the CPU for that frame's remaining cycles.");
    }

    [Fact]
    public void RtcEventsWakeAndAcknowledgeAtTickBoundaries()
    {
        var machine = SyntheticMachine.Create(timerInterrupt: true);
        WriteRtc(machine, 0x50, 6);
        WriteRtc(machine, 0x21, 0x80);
        machine.Bus.Write(0x780d, 0x500a);
        machine.Advance(Gpl951xx.TimebaseHz - 1);
        Assert.True(machine.Sleeping && (machine.Rtc.Registers[0x40] & 2) == 0,
            "RTC alarm does not fire before its tick boundary.");
        machine.Advance(1);
        Assert.True(!machine.Sleeping && (machine.Rtc.Registers[0x40] & 0x0b) == 0x0b,
            "RTC seconds, half-second and alarm flags wake an enabled sleeping device.");
        WriteRtc(machine, 0x40, 0xfe);
        Assert.True(machine.Rtc.Registers[0x40] == 0x0a, "Seconds status clears by writing zero to its bit.");
        WriteRtc(machine, 0x40, 0xf0);
        Assert.True((machine.Rtc.Registers[0x40] & 15) == 0, "All RTC time events acknowledge with write-zero-to-clear.");
    }

    [Fact]
    public void ResetPreservesRtcAndAdcAfterOfflineCatchUp()
    {
        var machine = SyntheticMachine.Create(timerInterrupt: true);
        machine.Advance(Gpl951xx.TimebaseHz / 3);
        ulong cycles = machine.Cycles;
        int samples = machine.Audio.Count;
        machine.AdvanceRtcSeconds(86400);
        Assert.True(machine.Cycles == cycles && machine.Instructions == 0 && machine.Audio.Count == samples,
            "Offline catch-up advances the RTC without replaying CPU or audio clocks.");
        machine.Advance(Gpl951xx.TimebaseHz - (Gpl951xx.TimebaseHz / 3));
        Assert.True(machine.Rtc.Ticks == 86401UL * 32768, "Offline catch-up preserves fractional RTC phase.");
        ulong ticks = machine.Rtc.Ticks;
        Assert.Throws<ArgumentOutOfRangeException>(() => machine.AdvanceRtcSeconds(ulong.MaxValue));
        Assert.Equal(ticks, machine.Rtc.Ticks);
        machine.Adc[5] = 0x8a00;
        machine.Reset();
        Assert.True(machine.Rtc.Ticks == ticks && machine.Rtc.CycleRemainder == 0 && machine.Adc[5] == 0x8a00,
            "Machine reset preserves battery-backed RTC and ADC inputs while resetting the fractional phase.");
    }

    [Fact]
    public void TimersUseIndependentPreloadsAndAssertIrq4()
    {
        Gpl951xx machine = SyntheticMachine.Create(timerInterrupt: true);
        // Timer E counts SYSCLK / 2 and Timer F SYSCLK: four and eight master ticks.
        machine.Bus.Write(0x7a24, 0xfffe);
        machine.Bus.Write(0x7a25, 0xfff8);
        machine.Bus.Write(0x7a20, 0x6060);
        machine.Bus.Write(0x7a21, 0x6060);
        machine.Advance(4);
        Assert.True((machine.Bus.Read(0x7a20) & 0x8000) != 0 && (machine.Bus.Read(0x7a21) & 0x8000) == 0,
            "Timer E and F use separate control and preload registers.");
        Assert.True((machine.Cpu.State.PendingInterrupts & (1 << 5)) != 0, "Enabled timer expiry asserts IRQ4.");
        machine.Bus.Write(0x7a20, 0xe060);
        Assert.True((machine.Cpu.State.PendingInterrupts & (1 << 5)) == 0, "Timer acknowledgement clears its IRQ level.");
        machine.Advance(4);
        Assert.True((machine.Bus.Read(0x7a21) & 0x8000) != 0, "Timer F expires at its own preload.");
    }

    // Firmware measures SYSCLK/256 over ten periods of the 1024 Hz timebase with the gate
    // held high, and expects 3660 counts at 96 MHz; the crystal gates pass half of them.
    [Theory]
    [InlineData(0x2061, 3662)]
    [InlineData(0x2001, 1831)]
    [InlineData(0x2011, 1831)]
    public void ACrystalGateLetsATimerCountHalfOfTheTime(int control, int counts)
    {
        Gpl951xx machine = SyntheticMachine.Create();
        machine.Bus.Write(0x7807, 0x8008);
        machine.Bus.Write(0x7a00, (ushort)control);
        machine.Advance(Gpl951xx.TimebaseHz * 10 / 1024);
        Assert.Equal(counts, machine.Bus.Read(0x7a04));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(12_345_677)]
    public void AGatedTimerOverflowsAtTheSameTickHoweverTimeAdvances(ulong start)
    {
        Gpl951xx batched = Gated();
        Gpl951xx stepped = Gated();
        ulong elapsed = 0;
        while ((stepped.Bus.Read(0x7a08) & 0x8000) == 0)
        {
            stepped.Advance(1);
            elapsed++;
        }
        batched.Advance(elapsed - 1);
        Assert.Equal(0, batched.Bus.Read(0x7a08) & 0x8000);
        batched.Advance(1);
        Assert.Equal(0x8000, batched.Bus.Read(0x7a08) & 0x8000);

        Gpl951xx Gated()
        {
            Gpl951xx machine = SyntheticMachine.Create();
            machine.Bus.Write(0x7807, 0x8008);
            machine.Advance(start);
            machine.Bus.Write(0x7a0a, 0xffc0);
            machine.Bus.Write(0x7a08, 0x2001);
            return machine;
        }
    }

    [Fact]
    public void TimebaseAssertsIrq7AfterOneSecond()
    {
        var machine = SyntheticMachine.Create(timerInterrupt: true);
        machine.Bus.Write(0x78b0, 0xe001);
        machine.Advance(Gpl951xx.TimebaseHz - 1);
        Assert.True((machine.Bus.Read(0x78b0) & 0x8000) == 0, "The 1 Hz timebase does not fire early.");
        machine.Advance(1);
        Assert.True((machine.Cpu.State.PendingInterrupts & (1 << 8)) != 0, "The 1 Hz timebase asserts IRQ7.");
        machine.Bus.Write(0x78b0, 0xe001);
        Assert.True((machine.Cpu.State.PendingInterrupts & (1 << 8)) == 0, "Timebase acknowledgement clears IRQ7.");
    }

    [Fact]
    public void DmaWaitsForEnableAndReportsCompletion()
    {
        var machine = SyntheticMachine.Create(timerInterrupt: true);
        machine.Bus.Write(0x100, 0x1234);
        machine.Bus.Write(0x101, 0xabcd);
        machine.Bus.Write(0x7a81, 0x100);
        machine.Bus.Write(0x7a82, 0x200);
        machine.Bus.Write(0x7a83, 2);
        Assert.True(machine.Bus.Read(0x200) == 0, "Length latch waits for DMA enable.");
        machine.Bus.Write(0x7a80, 1);
        Assert.True(machine.Bus.Read(0x200) == 0x1234 && machine.Bus.Read(0x201) == 0xabcd,
            "DMA copies words through the memory bus.");
        Assert.True(machine.Bus.Read(0x7a81) == 0 && machine.Bus.Read(0x7a83) == 0 && machine.Bus.Read(0x7abf) == 1,
            "DMA clears transfer registers and records completion.");
        machine.Bus.Write(0x7abf, 1);
        Assert.True(machine.Bus.Read(0x7abf) == 0, "DMA completion flags are write-one-to-clear.");
    }

    [Fact]
    public void AdcReturnsTheSelectedInputAndAcknowledgesReadyFlags()
    {
        var machine = SyntheticMachine.Create();
        machine.Adc[5] = 0x8a00;
        machine.Bus.Write(0x79a1, 0x45);
        Assert.True((machine.Bus.Read(0x79a1) & 0x8080) == 0x8080 && machine.Bus.Read(0x79a2) == 0x8a00,
            "ADC conversion sets conversion-ready and ready-interrupt flags and returns the selected input.");
        machine.Bus.Write(0x79a1, 0x8035);
        Assert.True((machine.Bus.Read(0x79a1) & 0x8030) == 0,
            "ADC ready and conversion-error flags can be acknowledged without starting another conversion.");
    }

    [Fact]
    public void InstructionOvershootCarriesIntoTheNextFrame()
    {
        Gpl951xx machine = SyntheticMachine.Create(overshoot: true, timerInterrupt: true);
        machine.RunFrame();
        Assert.True(machine.Cycles == Gpl951xx.FrameCycles + 2, "Instruction execution may overshoot a frame boundary.");
        machine.RunFrame();
        Assert.True(machine.Cycles == Gpl951xx.FrameCycles * 2, "The next frame retains cycle overshoot without drift.");
    }

    [Fact]
    public void TimerGClocksDacAndSleepSilencesIt()
    {
        var machine = SyntheticMachine.Create(timerInterrupt: true);
        machine.Bus.Write(0x78f0, 0x6800);
        machine.Bus.Write(0x78f1, 0x1234);
        machine.Bus.Write(0x78e2, 0xf448);
        machine.Bus.Write(0x78e0, 0x2060);
        machine.Advance(6000);
        Assert.True(machine.Audio[^2] == 0x1234 && machine.Audio[^1] == 0,
            "Timer G clocks DAC channel A while the unused right channel stays silent.");
        Assert.True((machine.Cpu.State.PendingInterrupts & 2) != 0, "DAC service uses IRQ0.");
        machine.Bus.Write(0x780d, 0x500a);
        machine.Advance(1000);
        Assert.True(machine.Audio[^2] == 0 && machine.Audio[^1] == 0, "Sleep immediately silences the DAC outputs.");
        Assert.True(machine.Bus.Read(0x7d00) == 0 && machine.Bus.Read(0x7f00) == 0,
            "Upper sound register windows remain readable through the SoC bus.");
        machine.Bus.Write(0x7d00, 0x1234);
        Assert.True(machine.Bus.Read(0x7d00) == 0x1234,
            "Upper SPG register storage accepts writes without enabling additional playback voices.");
    }

    [Fact]
    public void SoundTicksBeforeMixingAndSaturatesBothChannels()
    {
        var sound = new TestSound();
        var machine = new Gpl951xx(sound: sound);
        machine.Bus.Write(0x78f0, 0x2800);
        machine.Bus.Write(0x78f1, 30000);
        machine.Bus.Write(0x78f8, 0x2000);
        machine.Bus.Write(0x78f9, unchecked((ushort)-30000));
        machine.Bus.Write(0x78e2, 0xfffe);
        machine.Bus.Write(0x78ea, 0xfffe);
        machine.Bus.Write(0x78e0, 0x2060);
        machine.Bus.Write(0x78e8, 0x2060);
        machine.Advance(1000);
        Assert.True(sound.Ticks == 1 && machine.Audio[0] == 32767 && machine.Audio[1] == -32768,
            "Connected sound ticks before output mixing, with signed saturation on both channels.");
        machine.Bus.Write(0x7c00, 0x1234);
        Assert.True(machine.Bus.Read(0x7c00) == 0x1234 && machine.AudioWrites == 3,
            "Sound register dispatch preserves write accounting.");
        machine.Reset();
        Assert.True(sound.Ticks == 0, "Machine reset resets the connected sound engine.");
    }

    private static void WriteRtc(Gpl951xx machine, ushort address, ushort value)
    {
        machine.Bus.Write(0x79f1, address);
        machine.Bus.Write(0x79f2, value);
        machine.Bus.Write(0x79f3, 1);
    }
}
