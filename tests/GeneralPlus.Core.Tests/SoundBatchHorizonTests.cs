// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Peripherals.Sound;
using Xunit;

namespace GeneralPlus.Core.Tests;

/// <summary>
/// The batch bound must never promise ticks during which the engine reads
/// an unstable word or, when observed, changes the channel status.
/// </summary>
public sealed class SoundBatchHorizonTests
{
    private const int MemoryWords = 0x4000;

    [Fact]
    public void IdleChannelsCanBeBatchedIndefinitely()
    {
        var memory = new ushort[MemoryWords];
        var sound = new SpgSoundProcessor(address => memory[address % MemoryWords]);

        Assert.Equal(500, sound.TicksSafeToBatch(500, statusObserved: true, Reader(memory)));
    }

    [Fact]
    public void OneShotBoundEndsBeforeItsEndMarker()
    {
        var memory = new ushort[MemoryWords];
        Array.Fill(memory, (ushort)0x1234);
        memory[0x1000 + 600] = 0xffff;
        // 16-bit one-shot at one sample per sound frame from 0x1000.
        SpgSoundProcessor sound = OneShot(memory, start: 0x1000);

        int ticks = sound.TicksSafeToBatch(2000, statusObserved: true, Reader(memory));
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
    public void UnobservedStatusDoesNotLimitTheBatch()
    {
        var memory = new ushort[MemoryWords];
        Array.Fill(memory, (ushort)0x1234);
        memory[0x1000 + 600] = 0xffff;
        SpgSoundProcessor sound = OneShot(memory, start: 0x1000);

        Assert.Equal(2000, sound.TicksSafeToBatch(2000, statusObserved: false, Reader(memory)));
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

        Assert.Equal(0, sound.TicksSafeToBatch(100, statusObserved: false, unstable));
    }

    /// <summary>
    /// Random voices of every format and tone mode, with envelopes, ramp-downs,
    /// end markers and random unstable words, checked after every tick.
    /// </summary>
    [Fact]
    public void BoundHoldsForRandomVoices()
    {
        int stops = 0;
        int unstableReads = 0;
        long promised = 0;
        for (int seed = 0; seed < 300; seed++)
        {
            var random = new Random(seed);
            ushort[] memory = RandomMemory(random);
            var unstable = new bool[MemoryWords];
            int unstableCount = random.Next(3) == 0 ? 0 : random.Next(1, 40);
            for (int index = 0; index < unstableCount; index++)
            {
                unstable[random.Next(MemoryWords)] = true;
            }
            long ticks = 0;
            long lastUnstableRead = -1;
            SpgSoundProcessor sound = RandomVoices(random, address =>
            {
                if (unstable[address % MemoryWords])
                {
                    lastUnstableRead = ticks;
                }
                return memory[address % MemoryWords];
            });
            StableWordReader read = (uint address, out ushort value) =>
            {
                value = memory[address % MemoryWords];
                return !unstable[address % MemoryWords];
            };
            long statusUntil = 0;
            long readsUntil = 0;
            ushort held = sound.ReadControl(0x0f);
            for (int step = 0; step < 3000; step++)
            {
                ushort status = sound.ReadControl(0x0f);
                bool observed = random.Next(2) == 0;
                int batch = sound.TicksSafeToBatch(random.Next(0, 2000), observed, read);
                promised += batch;
                readsUntil = Math.Max(readsUntil, ticks + batch);
                if (observed && ticks + batch > statusUntil)
                {
                    statusUntil = ticks + batch;
                    held = status;
                }
                // The tick counted here runs as tick number ticks + 1.
                ticks++;
                sound.Tick();
                ushort next = sound.ReadControl(0x0f);
                if (next != status)
                {
                    stops++;
                }
                if (lastUnstableRead == ticks)
                {
                    unstableReads++;
                    Assert.True(ticks > readsUntil, $"Seed {seed}, tick {ticks}: an unstable word was read within the bound.");
                }
                if (ticks <= statusUntil)
                {
                    Assert.True(next == held, $"Seed {seed}, tick {ticks}: status {next:x4} changed from {held:x4} within the bound.");
                }
            }
        }
        Assert.True(stops > 100, "The voices stop often enough to test the status bound.");
        Assert.True(unstableReads > 100, "The voices read unstable words often enough to test the memory bound.");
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

    private static SpgSoundProcessor RandomVoices(Random random, Func<uint, ushort> read)
    {
        var sound = new SpgSoundProcessor(read);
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
