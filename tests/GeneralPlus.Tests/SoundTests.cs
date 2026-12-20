// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics.CodeAnalysis;
using GeneralPlus.Core.Chips.Gpl951xx;
using GeneralPlus.Core.Peripherals.Sound;

static partial class SoundTests
{
    private static int _checks;

    public static void Run()
    {
        var sound = new SpgSoundProcessor(_ => 0);
        SpgSoundState initial = sound.CaptureState();
        Expect(initial.EnvelopeFrames.All(value => value == 0x04040404),
            "Register reset preserves the reference's envelope-counter byte-fill pattern.");
        Expect(sound.ReadControl(0x14) == 0x3f && sound.ReadControl(0x15) == 0x3f,
            "Register reset sets reference repeat and envelope-mode defaults.");
        sound.WriteRegister(3, 0xffff);
        Expect(sound.ReadRegister(3) == 0x7f7f, "Voice pan/volume writes apply the reference mask.");
        sound.WritePhaseRegister(0, 0xffff);
        Expect(sound.ReadPhaseRegister(0) == 7, "Phase-high writes preserve only three bits.");
        Expect(sound.ReadRegister(0x100) == 0 && sound.ReadRegister(0x1ff) == 0
            && sound.ReadPhaseRegister(0x100) == 0 && sound.ReadPhaseRegister(0x1ff) == 0,
            "The full mapped voice and phase register windows are readable before playback is implemented.");
        ExpectThrows<ArgumentOutOfRangeException>(() => sound.ReadRegister(0x200), "Voice reads stop at the mapped window boundary.");
        ExpectThrows<ArgumentOutOfRangeException>(() => sound.ReadPhaseRegister(0x200), "Phase reads stop at the mapped window boundary.");
        sound.WritePhaseRegister(0x100, 1);
        sound.WriteRegister(0x1ff, 0xbeef);
        Expect(sound.ReadPhaseRegister(0x100) == 1 && sound.ReadRegister(0x1ff) == 0xbeef,
            "Upper mapped storage retains writes without indexing the 16-voice playback arrays.");

        sound.WriteControl(1, 127);
        sound.WriteControl(0x0d, 0xc0);
        sound.WriteControl(0x10, 0xc000);
        sound.WriteControl(0x11, 0x4000);
        sound.Tick();
        Expect(sound.LeftSample == 4064 && sound.RightSample == -4064,
            "Software wave input uses signed centering and reference volume scaling.");
        for (int i = 1; i < 1024; i++)
        {
            sound.Tick();
        }
        Expect(sound.OutputPhase == 0, "1024 host sample clocks produce exactly 1500 internal sample clocks.");
        short previous = sound.LeftSample;
        sound.Reset();
        Expect(sound.LeftSample == previous, "Reset preserves the last output until the next sample tick.");
        sound.Tick();
        Expect(sound.LeftSample == 0 && sound.RightSample == 0, "A reset engine becomes silent on its next sample clock.");

        bool beatAsserted = false;
        sound.BeatInterrupt = asserted => beatAsserted = asserted;
        sound.WriteControl(4, 1);
        sound.WriteControl(5, 0x8001);
        sound.Tick();
        Expect(beatAsserted && (sound.ReadControl(5) & 0x4000) != 0,
            "Beat expiry records status and invokes the enabled IRQ callback.");
        sound.WriteControl(5, 0x4001);
        Expect(!beatAsserted, "Beat acknowledgement clears the callback level.");

        sound = Voice(_ => 0xffff, 0x5000);
        sound.Tick();
        Expect(sound.ReadControl(15) == 0 && sound.ReadControl(11) == 0,
            "One-shot 16-bit PCM terminates on FFFF without inventing an ADPCM stop flag.");
        sound = Voice(_ => 0xffff, 0x9000);
        sound.Tick();
        Expect(sound.ReadControl(15) == 0 && sound.ReadControl(11) == 1,
            "One-shot ADPCM terminates on FFFF and sets the reference stop flag.");
        sound = Voice(_ => 0, 0x8000);
        sound.WriteRegister(11, 0x1234);
        for (int i = 0; i < 16; i++)
        {
            sound.Tick();
        }
        int signal = sound.CaptureState().ImaDecoders[0].Signal;
        Expect(signal != 0, "Software ADPCM updates the decoder signal.");
        sound.Reset();
        Expect(sound.CaptureState().ImaDecoders[0].Signal == signal,
            "Register reset does not erase inactive decoder history.");
        SpgSoundState detached = sound.CaptureState();
        detached.ControlRegisters[1] = 0xffff;
        Expect(sound.ReadControl(1) == 0, "Diagnostic snapshots do not expose mutable engine arrays.");

        var machine = new Gpl951xx();
        Expect(machine.Sound is SpgSoundProcessor && machine.Bus.Read(0x7c00) == 0,
            "The SoC connects the managed SPG engine by default.");
        machine.Bus.Write(0x7c03, 0xffff);
        Expect(machine.Bus.Read(0x7c03) == 0x7f7f && machine.AudioWrites == 1,
            "The SoC dispatches SPG register masks and tracks writes.");
        var engine = (SpgSoundProcessor)machine.Sound;
        engine.WriteControl(1, 127);
        engine.WriteControl(0x0d, 0xc0);
        engine.WriteControl(0x10, 0xc000);
        machine.Bus.Write(0x78f0, 0x2000);
        machine.Bus.Write(0x78f1, 1000);
        machine.Bus.Write(0x78e2, 0xfffe);
        machine.Bus.Write(0x78e0, 0x2000);
        machine.Advance(1000);
        Expect(machine.Audio[0] == 5064 && machine.Audio[1] == 0,
            "The SoC sums SPG output with timer-clocked DAC output at the sample boundary.");
        CheckAdpcm36();
        Console.WriteLine($"PASS: {_checks} managed SPG sound regression checks.");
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

    private static void Expect([DoesNotReturnIf(false)] bool condition, string message)
    {
        _checks++;
        if (!condition)
        {
            throw new Exception(message);
        }
    }

    private static void ExpectThrows<T>(Action action, string message) where T : Exception
    {
        try
        {
            action();
        }
        catch (T)
        {
            _checks++;
            return;
        }

        throw new Exception(message);
    }
}
