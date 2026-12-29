// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Peripherals.Sound;
using GeneralPlus.Core.Storage;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests;

/// <summary>Checkpoints whose checksum is right but whose state no machine can reach.</summary>
public sealed class CheckpointValidationTests
{
    private const double BeatPeriod = 4.0 / 281250;
    private const int TimerSize = 20;

    // Offsets from the beat timer's period, which follows the beat count and, before it,
    // three 16-entry word arrays, the phases and the rates of the 16 channels.
    private const int Beat = 0;
    private const int ChannelPhase = -2 - (3 * 64) - 128;
    private const int ChannelRate = ChannelPhase - 128;
    private const int ChannelTimer = TimerSize + 4;

    [Theory]
    [InlineData(Beat, 0.0)]
    [InlineData(Beat, -1.0)]
    [InlineData(Beat, 1e-300)]
    [InlineData(Beat + 8, -1e12)]
    [InlineData(ChannelTimer, 0.0)]
    [InlineData(ChannelTimer + 8, -1e12)]
    [InlineData(ChannelRate, 1e300)]
    [InlineData(ChannelRate, -1.0)]
    [InlineData(ChannelPhase, 1e300)]
    public void SoundTimingThatWouldStallPlaybackIsRejected(int offset, double value)
    {
        var machine = SyntheticMachine.Create();
        byte[] original = machine.CreateCheckpoint();
        byte[] damaged = (byte[])original.Clone();
        int beat = FindBeatTimer(machine, original);

        BinaryPrimitives.WriteDoubleLittleEndian(damaged.AsSpan(beat + offset), value);
        Sign(damaged);

        Assert.False(machine.TryRestoreCheckpoint(damaged, out string? error));
        Assert.Contains("hardware", error);
        Assert.True(original.AsSpan().SequenceEqual(machine.CreateCheckpoint()));
    }

    [Fact]
    public async Task DamagedStateIsRejectedUnchangedOrRuns()
    {
        // Emulation that never ends cannot be cancelled, only noticed.
        await Task.Run(RestoreDamagedCheckpoints, TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromMinutes(2), TestContext.Current.CancellationToken);
    }

    private static void RestoreDamagedCheckpoints()
    {
        var source = SyntheticMachine.Create();
        source.RunFrame();
        byte[] checkpoint = source.CreateCheckpoint();
        int sound = FindBeatTimer(source, checkpoint) + ChannelRate;
        var random = new Random(1);
        for (int run = 0; run < 400; run++)
        {
            byte[] damaged = (byte[])checkpoint.Clone();
            // Memory and pixels take any value, so damage the peripheral state after them.
            int offset = random.Next(sound, damaged.Length - 8);
            ulong value = random.Next(4) switch
            {
                0 => 0,
                1 => ulong.MaxValue,
                2 => BitConverter.DoubleToUInt64Bits(-1e12),
                _ => (ulong)random.NextInt64()
            };
            BinaryPrimitives.WriteUInt64LittleEndian(damaged.AsSpan(offset), value);
            Sign(damaged);
            var machine = SyntheticMachine.Create();
            byte[] before = machine.CreateCheckpoint();
            if (machine.TryRestoreCheckpoint(damaged, out _))
            {
                machine.RunFrame();
            }
            else
            {
                Assert.True(before.AsSpan().SequenceEqual(machine.CreateCheckpoint()), $"run {run}: a rejected checkpoint changed the machine");
            }
        }
    }

    // The sound state is found by its own archive, the beat timer in it by its period.
    private static int FindBeatTimer(Gpl951xx machine, byte[] checkpoint)
    {
        using var archive = new SessionArchive();
        Assert.IsType<SpgSoundProcessor>(machine.Sound).Archive(archive);
        byte[] sound = archive.ToArray();
        var period = new byte[8];
        BinaryPrimitives.WriteDoubleLittleEndian(period, BeatPeriod);
        int start = checkpoint.AsSpan().IndexOf(sound);
        int beat = sound.AsSpan().IndexOf(period);
        Assert.True(start > 0 && beat > 0);
        return start + beat;
    }

    private static void Sign(byte[] checkpoint)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(checkpoint.AsSpan(36),
            PersistenceHash.Compute(checkpoint.AsSpan(Gpl951xx.CheckpointHeaderSize)));
    }
}
