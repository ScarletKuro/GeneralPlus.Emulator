// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Audio;
using GeneralPlus.Core.Hardware;
using Xunit;

namespace GeneralPlus.Core.Tests;

/// <summary>
/// The channel status bound must never promise more ticks than the status
/// actually stays unchanged.
/// </summary>
public sealed class SoundStatusHorizonTests
{
    private const int MemoryWords = 0x4000;

    [Fact]
    public void IdleChannelsKeepTheirStatusIndefinitely()
    {
        var memory = new ushort[MemoryWords];
        var sound = new SpgSoundProcessor(address => memory[address % MemoryWords]);

        Assert.Equal(500, sound.TicksWithStableStatus(500, Reader(memory)));
    }

    [Fact]
    public void OneShotBoundEndsBeforeItsEndMarker()
    {
        var memory = new ushort[MemoryWords];
        Array.Fill(memory, (ushort)0x1234);
        memory[0x1000 + 600] = 0xffff;
        // 16-bit one-shot at one sample per sound frame from 0x1000.
        SpgSoundProcessor sound = OneShot(memory, start: 0x1000);

        int ticks = sound.TicksWithStableStatus(2000, Reader(memory));
        for (int tick = 0; tick < ticks; tick++)
        {
            sound.Tick();
        }
        Assert.Equal(1, sound.ReadControl(0x0f));
        // 600 samples last about 410 ticks; the bound may round down a little.
        Assert.InRange(ticks, 380, 410);
        for (int tick = 0; tick < 20 && sound.ReadControl(0x0f) != 0; tick++)
        {
            sound.Tick();
        }
        Assert.Equal(0, sound.ReadControl(0x0f));
    }

    [Fact]
    public void UnstableSampleMemoryAllowsNoTicksBeforeTheNextFetch()
    {
        var memory = new ushort[MemoryWords];
        SpgSoundProcessor sound = OneShot(memory, start: 0x1000);
        StableWordReader unstable = (uint _, out ushort value) =>
        {
            value = 0;
            return false;
        };

        Assert.Equal(0, sound.TicksWithStableStatus(100, unstable));
    }

    /// <summary>
    /// Random voices of every format and tone mode, with envelopes, ramp-downs
    /// and end markers, checked against the status after every tick.
    /// </summary>
    [Fact]
    public void BoundHoldsForRandomVoices()
    {
        int stops = 0;
        long promised = 0;
        for (int seed = 0; seed < 300; seed++)
        {
            var random = new Random(seed);
            ushort[] memory = RandomMemory(random);
            SpgSoundProcessor sound = RandomVoices(random, memory);
            StableWordReader read = Reader(memory);
            long ticks = 0;
            long holdUntil = 0;
            ushort held = sound.ReadControl(0x0f);
            for (int step = 0; step < 3000; step++)
            {
                ushort status = sound.ReadControl(0x0f);
                int stable = sound.TicksWithStableStatus(random.Next(0, 2000), read);
                promised += stable;
                if (ticks + stable > holdUntil)
                {
                    holdUntil = ticks + stable;
                    held = status;
                }
                sound.Tick();
                ticks++;
                ushort next = sound.ReadControl(0x0f);
                if (next != status)
                {
                    stops++;
                }
                if (ticks <= holdUntil)
                {
                    Assert.True(next == held, $"Seed {seed}, tick {ticks}: status {next:x4} changed from {held:x4} within the bound.");
                }
            }
        }
        Assert.True(stops > 100, "The voices stop often enough to test the bound.");
        Assert.True(promised > 300L * 3000 * 10, "The bound is not trivially zero.");
    }

    private static StableWordReader Reader(ushort[] memory)
    {
        return (uint address, out ushort value) =>
        {
            value = memory[address % MemoryWords];
            return true;
        };
    }

    private static SpgSoundProcessor OneShot(ushort[] memory, ushort start)
    {
        var sound = new SpgSoundProcessor(address => memory[address % MemoryWords]);
        sound.WriteRegister(0x00, start);
        sound.WriteRegister(0x01, 0x5000);
        sound.WriteRegister(0x03, 0x407f);
        sound.WriteRegister(0x05, 0x007f);
        sound.WritePhaseRegister(0x00, 2);
        sound.WritePhaseRegister(0x04, 0);
        sound.WriteControl(0x01, 0x7f);
        sound.WriteControl(0x15, 0xffff);
        sound.WriteControl(0x00, 1);
        return sound;
    }

    private static ushort[] RandomMemory(Random random)
    {
        var memory = new ushort[MemoryWords];
        for (int index = 0; index < memory.Length; index++)
        {
            memory[index] = random.Next(300) == 0 ? (ushort)0xffff : (ushort)random.Next(0, 0xffff);
        }
        return memory;
    }

    private static SpgSoundProcessor RandomVoices(Random random, ushort[] memory)
    {
        var sound = new SpgSoundProcessor(address => memory[address % MemoryWords]);
        int enabled = 0;
        int voices = random.Next(1, 5);
        for (int voice = 0; voice < voices; voice++)
        {
            int channel = random.Next(16);
            uint registers = (uint)channel << 4;
            ushort[] formats = [0x0000, 0x4000, 0x8000];
            ushort mode = (ushort)(formats[random.Next(formats.Length)] | (random.Next(3) << 12));
            sound.WriteRegister(registers | 0x00, (ushort)random.Next(0, 0x3000));
            sound.WriteRegister(registers | 0x01, mode);
            sound.WriteRegister(registers | 0x02, (ushort)random.Next(0, 0x3000));
            sound.WriteRegister(registers | 0x03, 0x407f);
            sound.WriteRegister(registers | 0x04, (ushort)random.Next(0, 0x10000));
            sound.WriteRegister(registers | 0x05, (ushort)((random.Next(0, 8) << 8) | random.Next(0, 0x80)));
            sound.WriteRegister(registers | 0x06, (ushort)((random.Next(0, 4) << 9) | (random.Next(2) << 8) | random.Next(0, 8)));
            sound.WriteRegister(registers | 0x08, (ushort)random.Next(0, 0x3000));
            sound.WriteRegister(registers | 0x0a, (ushort)((random.Next(0, 0x80) << 9) | random.Next(0, 4)));
            if (random.Next(3) == 0)
            {
                sound.WriteRegister(registers | 0x0d, 0x8000);
            }
            sound.WritePhaseRegister(registers | 0x00, (ushort)random.Next(0, 4));
            sound.WritePhaseRegister(registers | 0x03, (ushort)random.Next(0, 3));
            sound.WritePhaseRegister(registers | 0x04, (ushort)random.Next(0, 0x10000));
            enabled |= 1 << channel;
        }
        sound.WriteControl(0x01, 0x7f);
        for (uint clock = 0x06; clock <= 0x09; clock++)
        {
            sound.WriteControl(clock, (ushort)(random.Next(0, 0x10000) & 0x3333));
        }
        sound.WriteControl(0x15, (ushort)random.Next(0, 0x10000));
        sound.WriteControl(0x00, (ushort)enabled);
        sound.WriteControl(0x0a, (ushort)random.Next(0, 0x10000));
        return sound;
    }
}
