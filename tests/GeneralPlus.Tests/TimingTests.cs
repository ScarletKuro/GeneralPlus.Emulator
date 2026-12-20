// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics.CodeAnalysis;
using GeneralPlus.Core.Chips.Gpl951xx;

static partial class TimingTests
{
    private static int _checks;

    public static void Run()
    {
        SleepAndClockTests();
        TimerAndDmaTests();
        FrameAndSoundTests();
        Console.WriteLine($"PASS: {_checks} managed cycle/RTC/DMA/sleep regression checks.");
    }

    private static void SleepAndClockTests()
    {
        Gpl951xx machine = SyntheticMachine.Create();
        machine.Bus.Write(0x786f, 0x0e);
        machine.Bus.Write(0x78a7, 0x0e00);
        machine.Bus.Write(0x780d, 0x500a);
        uint pc = machine.Cpu.ProgramCounter;
        machine.RunFrame();
        Expect(machine.Sleeping && machine.Cpu.ProgramCounter == pc && machine.Instructions == 0,
            "Standby suspends CPU execution.");
        Expect(machine.Cycles == Gpl951xx.FrameCycles && machine.Audio.Count == 3200,
            "Standby retains frame and 48 kHz stereo sample clocks.");
        machine.SetButton(0, true, 0, 0);
        Expect(machine.Sleeping, "Unconfigured GPIO does not wake standby.");
        machine.SetButton(1, true);
        Expect(!machine.Sleeping && (machine.Bus.Read(0x78ab) & 0x400) != 0,
            "Enabled center-button edge wakes standby and records its key flag.");
        machine.RunFrame();
        Expect(machine.Instructions > 0 && machine.Cpu.ProgramCounter == pc,
            "Wake resumes the suspended synthetic program.");
        machine.Bus.Write(0x78ab, 0x400);
        machine.SetButton(1, true);
        Expect((machine.Bus.Read(0x78ab) & 0x400) == 0, "Holding a button does not create another edge.");
        machine.SetButton(1, false);
        machine.SetButton(1, true);
        Expect((machine.Bus.Read(0x78ab) & 0x400) != 0, "Release then press creates a new edge.");

        machine = SyntheticMachine.Create();
        WriteRtc(machine, 0x50, 6);
        WriteRtc(machine, 0x20, 16);
        machine.Bus.Write(0x780d, 0x500a);
        machine.RunFrame();
        Expect(!machine.Sleeping && machine.Instructions == 394000,
            "An alarm inside a sleeping frame resumes the CPU for that frame's remaining cycles.");

        machine = SyntheticMachine.Create();
        WriteRtc(machine, 0x50, 6);
        WriteRtc(machine, 0x21, 0x80);
        machine.Bus.Write(0x780d, 0x500a);
        machine.Advance(Gpl951xx.TimebaseHz - 1);
        Expect(machine.Sleeping && (machine.Rtc.Registers[0x40] & 2) == 0,
            "RTC alarm does not fire before its tick boundary.");
        machine.Advance(1);
        Expect(!machine.Sleeping && (machine.Rtc.Registers[0x40] & 0x0b) == 0x0b,
            "RTC seconds, half-second and alarm flags wake an enabled sleeping device.");
        WriteRtc(machine, 0x40, 0xfe);
        Expect(machine.Rtc.Registers[0x40] == 0x0a, "Seconds status clears by writing zero to its bit.");
        WriteRtc(machine, 0x40, 0xf0);
        Expect((machine.Rtc.Registers[0x40] & 15) == 0, "All RTC time events acknowledge with write-zero-to-clear.");

        machine = SyntheticMachine.Create();
        machine.Advance(Gpl951xx.TimebaseHz / 3);
        ulong cycles = machine.Cycles;
        int samples = machine.Audio.Count;
        machine.AdvanceRtcSeconds(86400);
        Expect(machine.Cycles == cycles && machine.Instructions == 0 && machine.Audio.Count == samples,
            "Offline catch-up advances the RTC without replaying CPU or audio clocks.");
        machine.Advance(Gpl951xx.TimebaseHz - Gpl951xx.TimebaseHz / 3);
        Expect(machine.Rtc.Ticks == 86401UL * 32768, "Offline catch-up preserves fractional RTC phase.");
        ulong ticks = machine.Rtc.Ticks;
        try
        {
            machine.AdvanceRtcSeconds(ulong.MaxValue);
            throw new Exception("Oversized RTC catch-up was accepted.");
        }
        catch (ArgumentOutOfRangeException)
        {
            Expect(machine.Rtc.Ticks == ticks, "Oversized RTC catch-up rejects before changing the counter.");
        }
        machine.Adc[5] = 0x8a00;
        machine.Reset();
        Expect(machine.Rtc.Ticks == ticks && machine.Rtc.CycleRemainder == 0 && machine.Adc[5] == 0x8a00,
            "Machine reset preserves battery-backed RTC and ADC inputs while resetting the fractional phase.");
    }

    private static void TimerAndDmaTests()
    {
        Gpl951xx machine = SyntheticMachine.Create();
        // Timer E counts SYSCLK / 2 and Timer F SYSCLK: four and eight master ticks.
        machine.Bus.Write(0x7a24, 0xfffe);
        machine.Bus.Write(0x7a25, 0xfff8);
        machine.Bus.Write(0x7a20, 0x6060);
        machine.Bus.Write(0x7a21, 0x6060);
        machine.Advance(4);
        Expect((machine.Bus.Read(0x7a20) & 0x8000) != 0 && (machine.Bus.Read(0x7a21) & 0x8000) == 0,
            "Timer E and F use separate control and preload registers.");
        Expect((machine.Cpu.State.PendingInterrupts & (1 << 5)) != 0, "Enabled timer expiry asserts IRQ4.");
        machine.Bus.Write(0x7a20, 0xe060);
        Expect((machine.Cpu.State.PendingInterrupts & (1 << 5)) == 0, "Timer acknowledgement clears its IRQ level.");
        machine.Advance(4);
        Expect((machine.Bus.Read(0x7a21) & 0x8000) != 0, "Timer F expires at its own preload.");

        machine = SyntheticMachine.Create();
        machine.Bus.Write(0x78b0, 0xe001);
        machine.Advance(Gpl951xx.TimebaseHz - 1);
        Expect((machine.Bus.Read(0x78b0) & 0x8000) == 0, "The 1 Hz timebase does not fire early.");
        machine.Advance(1);
        Expect((machine.Cpu.State.PendingInterrupts & (1 << 8)) != 0, "The 1 Hz timebase asserts IRQ7.");
        machine.Bus.Write(0x78b0, 0xe001);
        Expect((machine.Cpu.State.PendingInterrupts & (1 << 8)) == 0, "Timebase acknowledgement clears IRQ7.");

        machine = SyntheticMachine.Create();
        machine.Bus.Write(0x100, 0x1234);
        machine.Bus.Write(0x101, 0xabcd);
        machine.Bus.Write(0x7a81, 0x100);
        machine.Bus.Write(0x7a82, 0x200);
        machine.Bus.Write(0x7a83, 2);
        Expect(machine.Bus.Read(0x200) == 0, "Length latch waits for DMA enable.");
        machine.Bus.Write(0x7a80, 1);
        Expect(machine.Bus.Read(0x200) == 0x1234 && machine.Bus.Read(0x201) == 0xabcd,
            "DMA copies words through the memory bus.");
        Expect(machine.Bus.Read(0x7a81) == 0 && machine.Bus.Read(0x7a83) == 0 && machine.Bus.Read(0x7abf) == 1,
            "DMA clears transfer registers and records completion.");
        machine.Bus.Write(0x7abf, 1);
        Expect(machine.Bus.Read(0x7abf) == 0, "DMA completion flags are write-one-to-clear.");
        machine.Adc[5] = 0x8a00;
        machine.Bus.Write(0x79a1, 0x45);
        Expect((machine.Bus.Read(0x79a1) & 0x8080) == 0x8080 && machine.Bus.Read(0x79a2) == 0x8a00,
            "ADC conversion sets conversion-ready and ready-interrupt flags and returns the selected input.");
        machine.Bus.Write(0x79a1, 0x8035);
        Expect((machine.Bus.Read(0x79a1) & 0x8030) == 0,
            "ADC ready and conversion-error flags can be acknowledged without starting another conversion.");
    }

    private static void FrameAndSoundTests()
    {
        Gpl951xx machine = SyntheticMachine.Create(true);
        machine.RunFrame();
        Expect(machine.Cycles == Gpl951xx.FrameCycles + 2, "Instruction execution may overshoot a frame boundary.");
        machine.RunFrame();
        Expect(machine.Cycles == Gpl951xx.FrameCycles * 2, "The next frame retains cycle overshoot without drift.");

        machine = SyntheticMachine.Create();
        machine.Bus.Write(0x78f0, 0x6800);
        machine.Bus.Write(0x78f1, 0x1234);
        machine.Bus.Write(0x78e2, 0xf448);
        machine.Bus.Write(0x78e0, 0x2060);
        machine.Advance(6000);
        Expect(machine.Audio[^2] == 0x1234 && machine.Audio[^1] == 0,
            "Timer G clocks DAC channel A while the unused right channel stays silent.");
        Expect((machine.Cpu.State.PendingInterrupts & 2) != 0, "Chiikawa DAC service uses IRQ0.");
        machine.Bus.Write(0x780d, 0x500a);
        machine.Advance(1000);
        Expect(machine.Audio[^2] == 0 && machine.Audio[^1] == 0, "Sleep immediately silences the DAC outputs.");
        Expect(machine.Bus.Read(0x7d00) == 0 && machine.Bus.Read(0x7f00) == 0,
            "Upper sound register windows remain readable through the SoC bus.");
        machine.Bus.Write(0x7d00, 0x1234);
        Expect(machine.Bus.Read(0x7d00) == 0x1234,
            "Upper SPG register storage accepts writes without enabling additional playback voices.");

        var sound = new TestSound();
        machine = new Gpl951xx(sound: sound);
        machine.Bus.Write(0x78f0, 0x2000);
        machine.Bus.Write(0x78f1, 30000);
        machine.Bus.Write(0x78f8, 0x2000);
        machine.Bus.Write(0x78f9, unchecked((ushort)-30000));
        machine.Bus.Write(0x78e2, 0xfffe);
        machine.Bus.Write(0x78ea, 0xfffe);
        machine.Bus.Write(0x78e0, 0x2000);
        machine.Bus.Write(0x78e8, 0x2000);
        machine.Advance(1000);
        Expect(sound.Ticks == 1 && machine.Audio[0] == 32767 && machine.Audio[1] == -32768,
            "Connected sound ticks before output mixing, with signed saturation on both channels.");
        machine.Bus.Write(0x7c00, 0x1234);
        Expect(machine.Bus.Read(0x7c00) == 0x1234 && machine.AudioWrites == 3,
            "Sound register dispatch preserves write accounting.");
        machine.Reset();
        Expect(sound.Ticks == 0, "Machine reset resets the connected sound engine.");
    }

    private static void WriteRtc(Gpl951xx machine, ushort address, ushort value)
    {
        machine.Bus.Write(0x79f1, address);
        machine.Bus.Write(0x79f2, value);
        machine.Bus.Write(0x79f3, 1);
    }

    private static void Expect([DoesNotReturnIf(false)] bool condition, string message)
    {
        _checks++;
        if (!condition)
        {
            throw new Exception(message);
        }
    }
}
