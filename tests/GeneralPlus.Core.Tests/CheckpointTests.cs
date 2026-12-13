// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Hardware;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class CheckpointTests
{
    [Fact]
    public void VersionTwoCheckpointImportsIntoTheSharedTimingFormat()
    {
        var source = SyntheticMachine.Create();
        source.RunFrame();
        byte[] current = source.CreateCheckpoint();
        // This synthetic board has no sensor or external LCD. Its current
        // prefix is ten bytes and its timing/WAIT suffix is 34 bytes (version 7
        // adds LCD bus state only with an external LCD; version 8 one byte for
        // an empty microphone FIFO).
        ReadOnlySpan<byte> oldPayload = current.AsSpan(Gpl951xx.CheckpointHeaderSize + 10,
            current.Length - Gpl951xx.CheckpointHeaderSize - 10 - 34);
        var legacy = new byte[Gpl951xx.CheckpointHeaderSize + oldPayload.Length];
        current.AsSpan(0, Gpl951xx.CheckpointHeaderSize).CopyTo(legacy);
        oldPayload.CopyTo(legacy.AsSpan(Gpl951xx.CheckpointHeaderSize));
        BinaryPrimitives.WriteUInt32LittleEndian(legacy.AsSpan(8), 2);
        BinaryPrimitives.WriteUInt64LittleEndian(legacy.AsSpan(28), (ulong)oldPayload.Length);
        BinaryPrimitives.WriteUInt64LittleEndian(legacy.AsSpan(36), PersistenceHash.Compute(oldPayload));
        var restored = SyntheticMachine.Create();

        Assert.True(restored.TryRestoreCheckpoint(legacy, out string? error), error);
        Assert.True(current.AsSpan().SequenceEqual(restored.CreateCheckpoint()));
        source.RunFrame();
        restored.RunFrame();
        Assert.True(source.CreateCheckpoint().AsSpan().SequenceEqual(restored.CreateCheckpoint()));
    }

    [Fact]
    public void InvalidFractionalClockStateRollsBackTheEntireRestore()
    {
        var machine = SyntheticMachine.Create();
        byte[] original = machine.CreateCheckpoint();
        byte[] damaged = (byte[])original.Clone();
        // The last clock-phase word, before the WAIT flag and an empty microphone FIFO.
        BinaryPrimitives.WriteUInt64LittleEndian(damaged.AsSpan(damaged.Length - 10), 0);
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
