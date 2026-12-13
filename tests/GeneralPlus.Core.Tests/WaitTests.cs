// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Hardware;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class WaitTests
{
    [Fact]
    public void WaitStopsCpuExecutionAndPreservesAudioAndRtcClocks()
    {
        var machine = SyntheticMachine.Create();
        machine.Bus.Write(0x780c, 0x5005);
        uint pc = machine.Cpu.ProgramCounter;
        machine.RunFrame();

        Assert.True(machine.Waiting);
        Assert.False(machine.Sleeping);
        Assert.Equal(0ul, machine.Instructions);
        Assert.Equal(pc, machine.Cpu.ProgramCounter);
        Assert.Equal(Gpl951xx.FrameCycles, machine.Cycles);
        Assert.Equal(3200, machine.Audio.Count);
        Assert.True(machine.Rtc.Ticks > 0);
    }

    [Fact]
    public void TimerInterruptWakesWaitAtItsExactDeadline()
    {
        var machine = SyntheticMachine.Create();
        ConfigureIrq(machine);
        machine.Bus.Write(0x7a24, 0xfffe);
        machine.Bus.Write(0x7a20, 0x6060);
        machine.Bus.Write(0x780c, 0x5005);
        machine.StepInstruction();

        Assert.False(machine.Waiting);
        Assert.Equal(0ul, machine.Instructions);
        Assert.Equal(8ul, machine.Cycles); // Four timer ticks + four entry cycles.
        Assert.Equal(0x200u, machine.Cpu.ProgramCounter);
        Assert.Equal(1u, machine.Cpu.State.Irq);
    }

    [Fact]
    public void MaskedInterruptLeavesCpuWaitingUntilItIsEnabled()
    {
        var machine = SyntheticMachine.Create();
        ConfigureIrq(machine);
        machine.Cpu.State.EnableIrq = 0;
        machine.Bus.Write(0x7a24, 0xfffe);
        machine.Bus.Write(0x7a20, 0x6060);
        machine.Bus.Write(0x780c, 0x5005);
        machine.StepInstruction();
        Assert.True(machine.Waiting);
        Assert.Equal(4ul, machine.Cycles);
        machine.Cpu.State.EnableIrq = 1;
        machine.StepInstruction();
        Assert.False(machine.Waiting);
        Assert.Equal(8ul, machine.Cycles);
    }

    [Fact]
    public void FirmwareWaitDoesNotExecuteTheFollowingInstructionBeforeWakeup()
    {
        ushort[] words = [0x9309, 0x5005, 0xd319, 0x780c, 0x9447];
        var machine = SyntheticMachine.Create();
        for (int index = 0; index < words.Length; index++)
        {
            machine.Bus.Write((uint)(0x100 + index), words[index]);
        }
        machine.Cpu.SetProgramCounter(0x100);
        machine.StepInstruction();
        machine.StepInstruction();
        Assert.True(machine.Waiting);
        machine.RunFrame();
        Assert.Equal(0x104u, machine.Cpu.ProgramCounter);
        Assert.Equal(0u, machine.Cpu.State.Registers[2]);
        Assert.Equal(2ul, machine.Instructions);
    }

    [Fact]
    public void WaitingCheckpointResumesWithoutLosingItsDeadline()
    {
        var source = SyntheticMachine.Create();
        ConfigureIrq(source);
        source.Bus.Write(0x7a24, 0xfffe);
        source.Bus.Write(0x7a20, 0x6060);
        source.Advance(3);
        source.Bus.Write(0x780c, 0x5005);
        byte[] checkpoint = source.CreateCheckpoint();
        var restored = SyntheticMachine.Create();
        Assert.True(restored.TryRestoreCheckpoint(checkpoint, out string? error), error);
        Assert.True(restored.Waiting);
        source.StepInstruction();
        restored.StepInstruction();
        Assert.Equal(8ul, restored.Cycles);
        Assert.False(restored.Waiting);
        Assert.True(source.CreateCheckpoint().AsSpan().SequenceEqual(restored.CreateCheckpoint()));
    }

    [Fact]
    public void VersionFiveCheckpointLoadsWithCpuRunning()
    {
        var source = SyntheticMachine.Create();
        byte[] current = source.CreateCheckpoint();
        // Version 6 appended the WAIT flag; version 8 then an empty microphone FIFO.
        byte[] previous = current[..^2];
        BinaryPrimitives.WriteUInt32LittleEndian(previous.AsSpan(8), 5);
        BinaryPrimitives.WriteUInt64LittleEndian(previous.AsSpan(28), (ulong)(previous.Length - Gpl951xx.CheckpointHeaderSize));
        BinaryPrimitives.WriteUInt64LittleEndian(previous.AsSpan(36),
            Storage.PersistenceHash.Compute(previous.AsSpan(Gpl951xx.CheckpointHeaderSize)));
        source.Bus.Write(0x780c, 0x5005);
        Assert.True(source.TryRestoreCheckpoint(previous, out string? error), error);
        Assert.False(source.Waiting);
    }

    private static void ConfigureIrq(Gpl951xx machine)
    {
        machine.Cpu.VectorBase = 0x100;
        machine.Bus.Write(0x10c, 0x200);
        machine.Cpu.State.EnableIrq = 1;
        machine.Cpu.State.Registers[0] = 0x1000;
    }

    /// <summary>
    /// Stepping a sleeping machine advances idle time in slices, and must end
    /// each frame exactly where running it does: an idle slice that crossed
    /// the frame boundary would complete the frame late.
    /// </summary>
    [Fact]
    public void SteppingWhileAsleepEndsFramesWhereRunningDoes()
    {
        var stepped = SyntheticMachine.Create();
        var running = SyntheticMachine.Create();
        // Fall asleep off a 1000-tick boundary, as firmware does after running
        // code: idle slices then end short of the frame boundary.
        stepped.Advance(123);
        running.Advance(123);
        stepped.Bus.Write(0x780d, 0x500a);
        running.Bus.Write(0x780d, 0x500a);

        for (ulong frame = 1; frame <= 2; frame++)
        {
            while (stepped.Frames < frame)
            {
                stepped.StepInstruction();
            }
            running.RunFrame();

            Assert.True(stepped.Sleeping);
            Assert.Equal(frame * Gpl951xx.FrameCycles, stepped.Cycles);
            Assert.Equal(running.Cycles, stepped.Cycles);
            Assert.Equal(running.CreateCheckpoint(), stepped.CreateCheckpoint());
        }
    }
}
