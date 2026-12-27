// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.IO.Compression;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Storage;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class CheckpointTests
{
    // The files are checkpoints those releases themselves wrote after three frames of the
    // synthetic program, with a motion sensor fitted: one for each layout ever released.
    [Theory]
    [InlineData("3.0.0")]
    [InlineData("3.1.0")]
    [InlineData("3.4.0")]
    [InlineData("4.0.0-preview.3")]
    [InlineData("4.0.0-preview.4")]
    public void CheckpointsWrittenByReleasesRestore(string release)
    {
        using Stream? file = typeof(CheckpointTests).Assembly.GetManifestResourceStream($"release-{release}.checkpoint.gz");
        Assert.NotNull(file);
        using var checkpoint = new MemoryStream();
        using (var decompressed = new GZipStream(file, CompressionMode.Decompress))
        {
            decompressed.CopyTo(checkpoint);
        }
        var restored = SyntheticMachine.Create();

        Assert.True(restored.TryRestoreCheckpoint(checkpoint.ToArray(), out string? error), error);

        Assert.Equal(3UL, restored.Frames);
        Assert.Equal(new MotionSensorWiring(MotionSensorModel.Sh3001, 0x36, new I2cPins(5, 13, 5, 14)), restored.MotionWiring);
        // Those releases drew random numbers from another generator, whose state must not leave these at zero.
        Assert.NotEqual(0, restored.Bus.Read(0x70e0));
        Assert.NotEqual(0, restored.Bus.Read(0x70e1));
        restored.RunFrame();
        Assert.Equal(4UL, restored.Frames);
    }

    public static TheoryData<uint> ReleasedVersions => [.. Gpl951xx.ReleasedCheckpointVersions];

    [Theory]
    [MemberData(nameof(ReleasedVersions))]
    public void ReleasedCheckpointsStillRestore(uint version)
    {
        var source = SyntheticMachine.Create();
        source.RunFrame();
        byte[] released = source.CreateCheckpoint(version);
        var restored = SyntheticMachine.Create();

        Assert.True(restored.TryRestoreCheckpoint(released, out string? error), error);
        Assert.Equal(source.CreateCheckpoint(), restored.CreateCheckpoint());
        source.RunFrame();
        restored.RunFrame();
        Assert.Equal(source.CreateCheckpoint(), restored.CreateCheckpoint());
    }

    [Fact]
    public void CheckpointsRecordTheBoardIdentity()
    {
        var source = SyntheticMachine.Create();
        source.BoardIdentity = 0x1234_5678_9abc_def0;
        source.RunFrame();
        byte[] current = source.CreateCheckpoint();
        byte[] released = source.CreateCheckpoint(Gpl951xx.ReleasedCheckpointVersions[0]);
        var restored = SyntheticMachine.Create();
        restored.BoardIdentity = 42;

        Assert.True(restored.TryRestoreCheckpoint(current, out string? error), error);
        Assert.Equal(0x1234_5678_9abc_def0UL, restored.BoardIdentity);
        Assert.True(restored.TryRestoreCheckpoint(released, out error), error);
        Assert.Equal(0UL, restored.BoardIdentity);
    }

    [Fact]
    public void RestoreRunsAtTheClockTheRegistersSelect()
    {
        var source = SyntheticMachine.Create();
        // Fast PLL at 48 MHz without C_CLK96M_En.
        source.Bus.Write(0x7817, 0x000c);
        source.Bus.Write(0x7807, 0x8000);
        source.RunFrame();
        byte[] checkpoint = source.CreateCheckpoint();
        // The same session as an older reading of the registers saved it: an 8 MHz CPU.
        byte[] stale = checkpoint.ToArray();
        BinaryPrimitives.WriteUInt64LittleEndian(stale.AsSpan(stale.Length - 20), 8_000_000);
        BinaryPrimitives.WriteUInt64LittleEndian(stale.AsSpan(36),
            PersistenceHash.Compute(stale.AsSpan(Gpl951xx.CheckpointHeaderSize)));
        var current = SyntheticMachine.Create();
        var resumed = SyntheticMachine.Create();

        Assert.True(current.TryRestoreCheckpoint(checkpoint, out string? error), error);
        Assert.True(resumed.TryRestoreCheckpoint(stale, out error), error);
        current.RunFrame();
        resumed.RunFrame();
        Assert.Equal(current.Instructions, resumed.Instructions);
    }

    // Development layouts were never released; reading them as either known layout would misread them.
    [Theory]
    [InlineData(5u)]
    [InlineData(7u)]
    [InlineData(8u)]
    [InlineData(9u)]
    public void DevelopmentLayoutsAreRejected(uint version)
    {
        var machine = SyntheticMachine.Create();
        byte[] checkpoint = machine.CreateCheckpoint();
        BinaryPrimitives.WriteUInt32LittleEndian(checkpoint.AsSpan(8), version);

        Assert.False(machine.TryRestoreCheckpoint(checkpoint, out string? error));
        Assert.Contains("incompatible", error);
    }

    [Fact]
    public void InvalidFractionalClockStateRollsBackTheEntireRestore()
    {
        var machine = SyntheticMachine.Create();
        byte[] original = machine.CreateCheckpoint();
        byte[] damaged = (byte[])original.Clone();
        // The CPU clock denominator, before the WAIT flag, an empty microphone FIFO, an empty card slot, the compressor and the board identity.
        BinaryPrimitives.WriteUInt64LittleEndian(damaged.AsSpan(damaged.Length - 48), 0);
        BinaryPrimitives.WriteUInt64LittleEndian(damaged.AsSpan(36),
            PersistenceHash.Compute(damaged.AsSpan(Gpl951xx.CheckpointHeaderSize)));

        Assert.False(machine.TryRestoreCheckpoint(damaged, out string? error));
        Assert.Contains("hardware", error);
        Assert.True(original.AsSpan().SequenceEqual(machine.CreateCheckpoint()));
    }

    [Fact]
    public void CheckpointRestoresRamCpuAndClockState()
    {
        var source = SyntheticMachine.Create();
        source.Bus.Write(0x123, 0x5678);
        source.Cpu.State.Registers[1] = 0x1234;
        source.Cpu.State.IrqShiftBuffer = 5;
        source.Cpu.State.FiqShiftBuffer = 7;
        source.RunFrame();
        byte[] checkpoint = source.CreateCheckpoint();
        var restored = SyntheticMachine.Create();

        bool success = restored.TryRestoreCheckpoint(checkpoint, out string? error);

        Assert.True(success, error);
        Assert.Null(error);
        Assert.Equal((ushort)0x5678, restored.Bus.Read(0x123));
        Assert.Equal(0x1234u, restored.Cpu.State.Registers[1]);
        Assert.Equal(source.Rtc.Ticks, restored.Rtc.Ticks);
        Assert.Equal(source.Cycles, restored.Cycles);
        Assert.True(checkpoint.AsSpan().SequenceEqual(restored.CreateCheckpoint()));
    }

    [Fact]
    public void ResumedMachineContinuesDeterministically()
    {
        var source = SyntheticMachine.Create();
        source.RunFrame();
        var restored = SyntheticMachine.Create();
        Assert.True(restored.TryRestoreCheckpoint(source.CreateCheckpoint(), out _));

        source.RunFrame();
        restored.RunFrame();

        Assert.True(source.CreateCheckpoint().AsSpan().SequenceEqual(restored.CreateCheckpoint()));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    [InlineData(12)]
    [InlineData(28)]
    [InlineData(36)]
    [InlineData(Gpl951xx.CheckpointHeaderSize)]
    public void CorruptCheckpointIsRejectedWithoutChangingMachine(int offset)
    {
        var machine = SyntheticMachine.Create();
        machine.Bus.Write(0x123, 0x5678);
        byte[] original = machine.CreateCheckpoint();
        byte[] damaged = (byte[])original.Clone();
        damaged[offset] ^= 0xff;

        bool success = machine.TryRestoreCheckpoint(damaged, out string? error);

        Assert.False(success);
        Assert.NotNull(error);
        Assert.True(original.AsSpan().SequenceEqual(machine.CreateCheckpoint()));
    }

    [Fact]
    public void CheckpointFromDifferentProgramIsRejected()
    {
        var source = SyntheticMachine.Create();
        var differentProgram = SyntheticMachine.Create(overshoot: true);

        Assert.False(differentProgram.TryRestoreCheckpoint(source.CreateCheckpoint(), out string? error));
        Assert.NotNull(error);
    }
}
