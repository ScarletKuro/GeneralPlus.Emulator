// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Peripherals.Sound;
using Xunit;

namespace GeneralPlus.Core.Tests.Peripherals.Sound;

public sealed partial class SoundTests
{
    [Fact]
    public void ResetAndRegisterWindowsPreserveHardwareDefaultsAndMasks()
    {
        var sound = new SpgSoundProcessor(_ => 0);
        SpgSoundState initial = sound.CaptureState();
        Assert.True(initial.EnvelopeFrames.All(value => value == 4),
            "Register reset starts the envelope counters at the shortest interval.");
        Assert.True(sound.ReadControl(0x14) == 0x3f && sound.ReadControl(0x15) == 0x3f,
            "Register reset sets reference repeat and envelope-mode defaults.");
        sound.WriteRegister(3, 0xffff);
        Assert.True(sound.ReadRegister(3) == 0x7f7f, "Voice pan/volume writes apply the reference mask.");
        sound.WritePhaseRegister(0, 0xffff);
        Assert.True(sound.ReadPhaseRegister(0) == 7, "Phase-high writes preserve only three bits.");
        Assert.True(sound.ReadRegister(0x100) == 0 && sound.ReadRegister(0x1ff) == 0
            && sound.ReadPhaseRegister(0x100) == 0 && sound.ReadPhaseRegister(0x1ff) == 0,
            "The full mapped voice and phase register windows are readable before playback is implemented.");
        Assert.ThrowsAny<ArgumentOutOfRangeException>(() => sound.ReadRegister(0x200));
        Assert.ThrowsAny<ArgumentOutOfRangeException>(() => sound.ReadPhaseRegister(0x200));
        sound.WritePhaseRegister(0x100, 1);
        sound.WriteRegister(0x1ff, 0xbeef);
        Assert.True(sound.ReadPhaseRegister(0x100) == 1 && sound.ReadRegister(0x1ff) == 0xbeef,
            "Upper mapped storage retains writes without indexing the 16-voice playback arrays.");
    }

    [Fact]
    public void SoftwareWaveAndBeatInterruptFollowSampleTiming()
    {
        var sound = new SpgSoundProcessor(_ => 0);
        sound.WriteControl(1, 127);
        sound.WriteControl(0x0d, 0xc0);
        sound.WriteControl(0x10, 0xc000);
        sound.WriteControl(0x11, 0x4000);
        sound.Tick();
        Assert.True(sound.LeftSample == 0x4000 && sound.RightSample == -0x4000,
            "Software wave input uses signed centering and joins the output past its volume.");
        for (int i = 1; i < 1024; i++)
        {
            sound.Tick();
        }
        Assert.True(sound.OutputPhase == 0, "1024 host sample clocks produce exactly 1500 internal sample clocks.");
        short previous = sound.LeftSample;
        sound.Reset();
        Assert.True(sound.LeftSample == previous, "Reset preserves the last output until the next sample tick.");
        sound.Tick();
        Assert.True(sound.LeftSample == 0 && sound.RightSample == 0, "A reset engine becomes silent on its next sample clock.");

        bool beatAsserted = false;
        sound.BeatInterrupt = asserted => beatAsserted = asserted;
        sound.WriteControl(4, 1);
        sound.WriteControl(5, 0x8001);
        sound.Tick();
        Assert.True(beatAsserted && (sound.ReadControl(5) & 0x4000) != 0,
            "Beat expiry records status and invokes the enabled IRQ callback.");
        sound.WriteControl(5, 0x4001);
        Assert.True(!beatAsserted, "Beat acknowledgement clears the callback level.");
    }

    [Fact]
    public void VoiceTerminationAndDecoderHistorySurviveReset()
    {
        var sound = Voice(_ => 0xffff, 0x5000);
        sound.Tick();
        Assert.True(sound.ReadControl(15) == 0 && (sound.ReadControl(11) & 1) == 1,
            "One-shot 16-bit PCM terminates on FFFF and sets the stop flag.");
        sound = Voice(_ => 0xffff, 0x9000);
        sound.Tick();
        Assert.True(sound.ReadControl(15) == 0 && (sound.ReadControl(11) & 1) == 1,
            "One-shot ADPCM terminates on FFFF and sets the stop flag.");
        sound = Voice(_ => 0, 0x8000);
        sound.WriteRegister(11, 0x1234);
        for (int i = 0; i < 16; i++)
        {
            sound.Tick();
        }
        int signal = sound.CaptureState().ImaDecoders[0].Signal;
        Assert.True(signal != 0, "Software ADPCM updates the decoder signal.");
        sound.Reset();
        Assert.True(sound.CaptureState().ImaDecoders[0].Signal == signal,
            "Register reset does not erase inactive decoder history.");
        SpgSoundState detached = sound.CaptureState();
        detached.ControlRegisters[1] = 0xffff;
        Assert.True(sound.ReadControl(1) == 0, "Diagnostic snapshots do not expose mutable engine arrays.");
    }

    [Fact]
    public void TimerDacAndSoundEngineMixAtTheSampleBoundary()
    {
        var machine = new Gpl951xx();
        Assert.True(machine.Sound is SpgSoundProcessor && machine.Bus.Read(0x7c00) == 0,
            "The SoC connects the managed SPG engine by default.");
        machine.Bus.Write(0x7c03, 0xffff);
        Assert.True(machine.Bus.Read(0x7c03) == 0x7f7f && machine.AudioWrites == 1,
            "The SoC dispatches SPG register masks and tracks writes.");
        var engine = (SpgSoundProcessor)machine.Sound;
        engine.WriteControl(1, 127);
        engine.WriteControl(0x0d, 0xc0);
        engine.WriteControl(0x10, 0xc000);
        machine.Bus.Write(0x78f0, 0x2000);
        machine.Bus.Write(0x78f1, 1000);
        machine.Bus.Write(0x78e2, 0xfffe);
        machine.Bus.Write(0x78e0, 0x2060);
        machine.Advance(1000);
        Assert.True(machine.Audio[0] == 0x4000 + 1000 && machine.Audio[1] == 0,
            "The SoC sums SPG output with timer-clocked DAC output at the sample boundary.");
    }

    private static SpgSoundProcessor Voice(Func<uint, ushort> read, ushort mode)
    {
        var sound = new SpgSoundProcessor(read);
        sound.WriteRegister(1, mode);
        sound.WriteRegister(3, 0x407f);
        sound.WriteRegister(5, 127);
        sound.WritePhaseRegister(0, 2);
        sound.WritePhaseRegister(4, 0);
        sound.WriteControl(1, 127);
        sound.WriteControl(0x0d, 0x200);
        sound.WriteControl(0x15, 0xffff);
        sound.WriteControl(0, 1);
        return sound;
    }

    [Theory]
    [InlineData(0x5000)] // 16-bit samples
    [InlineData(0x1000)] // 8-bit samples
    [InlineData(0x9000)] // ADPCM
    public void AnEndedOneShotPlaysAgainOnceItsStopFlagIsCleared(int mode)
    {
        const uint start = 0x1000;
        var memory = new ushort[0x4000];
        Array.Fill(memory, (ushort)0x1234);
        memory[start + 20] = 0xffff;
        var sound = new SpgSoundProcessor(memory);
        StartNote();
        sound.WriteControl(0x00, 1);
        Assert.Equal(1, sound.ReadControl(0x0f));

        RunToEnd();
        Assert.Equal(1, sound.ReadControl(0x0b) & 1);

        // The channel stays enabled; clearing the flag is what starts the next note.
        StartNote();
        Assert.Equal(0, sound.ReadControl(0x0f));
        sound.WriteControl(0x0b, 1);
        Assert.Equal(1, sound.ReadControl(0x0f));
        RunToEnd();

        void StartNote()
        {
            sound.WriteRegister(0x00, (ushort)start);
            sound.WriteRegister(0x01, (ushort)mode);
            sound.WriteRegister(0x03, 0x407f);
            sound.WriteRegister(0x05, 0x007f);
            sound.WritePhaseRegister(0x00, 2);
            sound.WritePhaseRegister(0x04, 0);
            sound.WriteControl(0x15, 0xffff);
        }

        void RunToEnd()
        {
            for (int tick = 0; tick < 200 && sound.ReadControl(0x0f) != 0; tick++)
            {
                sound.Tick();
            }
            Assert.Equal(0, sound.ReadControl(0x0f));
        }
    }
}
