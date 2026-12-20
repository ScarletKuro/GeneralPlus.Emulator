// SPDX-License-Identifier: GPL-2.0-or-later
using System.Reflection;
using GeneralPlus.Core.Peripherals.Sound;

static partial class SoundTests
{
    private static void CheckAdpcm36()
    {
        ushort[] data = [0x8214, 0x0001, 0x8024, 0x0000, 0xffff];
        SpgSoundProcessor sound = Voice(address => data[address], 0x9000);
        sound.WriteRegister(13, 0xbe00);
        // One internal sample per advance, independent of the host resampling clock.
        MethodInfo advance = typeof(SpgSoundProcessor).GetMethod("advance_channel",
            BindingFlags.NonPublic | BindingFlags.Instance)!;
        // Phase 0x20000 produces 70,312.5 Hz, exactly one synthesis step.
        Step();
        Expect(sound.ReadRegister(11) == (256 ^ 0x8000), "ADPCM36 decodes the first signed residual.");
        Step();
        Expect(sound.ReadRegister(11) == (240 ^ 0x8000) && sound.ReadRegister(0) == 2,
            "ADPCM36 uses predictor one and aligns a two-sample block to the next header.");
        Step();
        Expect(sound.ReadRegister(11) == (223 ^ 0x8000) && sound.ReadRegister(0) == 4,
            "ADPCM36 uses both predictor histories and the next block's own sample count.");
        Step();
        Expect(sound.ReadControl(15) == 0 && sound.ReadControl(11) == 1,
            "An ADPCM36 header end marker stops a one-shot voice.");

        data = [0x8004, 0xffff, 0xffff];
        sound = Voice(address => data[address], 0x9000);
        sound.WriteRegister(13, 0xbe00);
        Step();
        Expect(sound.ReadControl(15) == 1 && sound.ReadRegister(11) == 0x7f00,
            "FFFF within an ADPCM36 payload is signed sample data, not an end marker.");

        sound = Voice(_ => 0xffff, 0x5000);
        sound.WriteRegister(13, 0xbe00);
        sound.Tick();
        Expect(sound.ReadControl(15) == 0 && sound.ReadControl(11) == 0,
            "The ADPCM36 selector alone does not decode PCM data after an ADPCM attack.");

        void Step()
        {
            advance.Invoke(sound, [0]);
        }
    }
}
