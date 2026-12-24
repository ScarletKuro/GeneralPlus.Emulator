// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

public sealed class WaitTests
{
    /// <summary>A machine whose program jumps to itself, with interrupts able to reach it.</summary>
    private static Gpl162xx Chip(bool interrupts)
    {
        var image = new byte[2 * 528];
        "PGandnandn"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x300);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(24), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(64), 0xee41);
        var chip = new Gpl162xx(image);
        chip.Cpu.State.Registers[0] = 0x2000;
        chip.Cpu.State.EnableIrq = interrupts ? 1u : 0;
        chip.Write(0x7062, 1); // vertical blank interrupt
        return chip;
    }

    [Fact]
    public void WaitStopsTheCpuWhilePeripheralsRun()
    {
        Gpl162xx waiting = Chip(interrupts: false);
        Gpl162xx running = Chip(interrupts: false);
        waiting.Write(0x780c, 0x5005);
        ulong instructions = waiting.Instructions;

        waiting.RunFrame();
        running.RunFrame();

        Assert.True(waiting.Waiting);
        Assert.Equal(instructions, waiting.Instructions);
        Assert.True(running.Instructions > instructions);
        Assert.Equal(running.Frames, waiting.Frames);
        Assert.Equal(running.Audio.Count, waiting.Audio.Count);
        Assert.Empty(waiting.UnmodelledFeatures);
    }

    [Fact]
    public void AnInterruptWakesTheCpuAtItsEdge()
    {
        Gpl162xx chip = Chip(interrupts: true);
        chip.Write(0x780c, 0x5005);
        ulong start = chip.Cycles;

        chip.StepInstruction();

        Assert.False(chip.Waiting);
        Assert.Equal(1, chip.VerticalBlanks);
        Assert.Equal(1u, chip.Cpu.State.Irq);
        Assert.InRange(chip.Cycles, start + 1_599_000, 1_600_100ul);
    }

    [Fact]
    public void AnInterruptDuringTheWaitInstructionLeavesTheCpuRunning()
    {
        Gpl162xx chip = Chip(interrupts: true);
        const uint Program = 0x3000;
        chip.Write(Program, 0xd319); // [0x780c] = r1
        chip.Write(Program + 1, 0x780c);
        chip.Cpu.State.Registers[1] = 0x5005;
        chip.Cpu.PendingCycles = 1_600_000 - 1; // The vertical blank comes during the store.
        chip.Cpu.SetProgramCounter(Program);
        Assert.Equal(0, chip.VerticalBlanks);

        chip.StepInstruction();

        Assert.Equal(1, chip.VerticalBlanks);
        Assert.Equal(1u, chip.Cpu.State.Irq);
        Assert.False(chip.Waiting);
        ulong instructions = chip.Instructions;
        chip.StepInstruction();
        Assert.Equal(instructions + 1, chip.Instructions);
    }

    [Fact]
    public void OnlyTheKeyStopsTheCpu()
    {
        Gpl162xx chip = Chip(interrupts: false);

        chip.Write(0x780c, 0x500a);

        Assert.False(chip.Waiting);
    }

    [Fact]
    public void AWaitingMachineResumesFromItsCheckpointAndStepsLikeItRuns()
    {
        Gpl162xx original = Chip(interrupts: false);
        original.Write(0x780c, 0x5005);
        original.RunFrame();
        Gpl162xx restored = Chip(interrupts: false);

        Assert.True(restored.TryRestoreCheckpoint(original.CreateCheckpoint(), out string? error), error);
        Assert.True(restored.Waiting);

        original.Cpu.State.EnableIrq = 1;
        restored.Cpu.State.EnableIrq = 1;
        original.RunFrame();
        while (restored.Cycles < original.Cycles)
        {
            restored.StepInstruction();
        }
        Assert.False(original.Waiting);
        Assert.Equal(original.CreateCheckpoint(), restored.CreateCheckpoint());
    }
}
