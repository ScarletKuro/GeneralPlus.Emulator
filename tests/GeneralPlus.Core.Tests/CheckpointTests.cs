// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class CheckpointTests
{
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
