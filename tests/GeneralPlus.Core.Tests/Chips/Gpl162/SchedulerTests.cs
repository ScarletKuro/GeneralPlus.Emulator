// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

/// <summary>The real-time clock's scheduler, whose ticks divide 96 million cycles a second.</summary>
public sealed class SchedulerTests
{
    private const uint Control = 0x7934;
    private const uint Status = 0x7935;
    private const uint Enable = 0x7936;
    private const uint InterruptStatus2 = 0x78a1;
    private const int Running = 0x8100;
    private const int Flag = 0x0100;
    private const uint Irq6 = 1u << (UnspCpu.Irq0Line + 6);

    private static Gpl162xx Chip(int selection)
    {
        var chip = new Gpl162xx(new byte[1 << 20], CartridgeFormat.Rom);
        chip.Write(Control, (ushort)(Running | selection));
        return chip;
    }

    private static void RunTo(Gpl162xx chip, long cycles)
    {
        chip.Cpu.PendingCycles = cycles;
    }

    [Theory]
    [InlineData(0, 6_000_000)]
    [InlineData(1, 3_000_000)]
    [InlineData(4, 375_000)]
    [InlineData(7, 46_875)]
    public void TheSelectedRateSetsTheFlag(int selection, long period)
    {
        Gpl162xx chip = Chip(selection);
        for (int tick = 1; tick <= 3; tick++)
        {
            RunTo(chip, (tick * period) - 1);
            Assert.Equal(0, chip.Read(Status) & Flag);
            RunTo(chip, tick * period);
            Assert.Equal(Flag, chip.Read(Status) & Flag);
            Assert.Equal(4, chip.Read(InterruptStatus2) & 4);

            chip.Write(Status, 0);
            Assert.Equal(Flag, chip.Read(Status) & Flag);
            chip.Write(Status, Flag);
            Assert.Equal(0, chip.Read(Status) & Flag);
            Assert.Equal(0, chip.Read(InterruptStatus2) & 4);
        }
    }

    [Theory]
    [InlineData(0x8000)]
    [InlineData(0x0100)]
    public void AStoppedClockOrSchedulerDoesNotTick(int control)
    {
        Gpl162xx chip = Chip(7);
        chip.Write(Control, (ushort)control);
        RunTo(chip, 1_000_000);
        Assert.Equal(0, chip.Read(Status) & Flag);
    }

    [Fact]
    public void AnEnabledTickRaisesIrq6UntilItsFlagIsCleared()
    {
        Gpl162xx chip = Chip(7);
        RunTo(chip, 50_000);
        Assert.Equal(Flag, chip.Read(Status) & Flag);
        Assert.Equal(0u, chip.Cpu.State.PendingInterrupts & Irq6);

        chip.Write(Enable, Flag);
        Assert.Equal(Irq6, chip.Cpu.State.PendingInterrupts & Irq6);
        chip.Write(Status, Flag);
        Assert.Equal(0u, chip.Cpu.State.PendingInterrupts & Irq6);
    }

    [Fact]
    public void ACheckpointContinuesTheTicks()
    {
        Gpl162xx chip = Chip(7);
        RunTo(chip, 50_000);
        chip.Write(Status, Flag);
        var restored = new Gpl162xx(new byte[1 << 20], CartridgeFormat.Rom);
        Assert.True(restored.TryRestoreCheckpoint(chip.CreateCheckpoint(), out string? error), error);
        RunTo(restored, 93_749);
        Assert.Equal(0, restored.Read(Status) & Flag);
        RunTo(restored, 93_750);
        Assert.Equal(Flag, restored.Read(Status) & Flag);
    }

    [Fact]
    public void TheClockIsEnabledAfterReset()
    {
        Gpl162xx chip = Chip(3);
        chip.Reset();
        Assert.Equal(0x8000, chip.Read(Control));
    }
}
