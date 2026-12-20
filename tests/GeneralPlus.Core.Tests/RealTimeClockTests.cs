// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951xx;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class RealTimeClockTests
{
    [Fact]
    public void SplitCycleAdvancementPreservesFractionalPhase()
    {
        var clock = new RealTimeClock();

        clock.AdvanceCycles(Gpl951xx.TimebaseHz / 3, sleeping: false);
        clock.AdvanceCycles(Gpl951xx.TimebaseHz - Gpl951xx.TimebaseHz / 3, sleeping: false);

        Assert.Equal(RealTimeClock.TicksPerSecond, clock.Ticks);
        Assert.Equal(0ul, clock.CycleRemainder);
    }

    [Fact]
    public void AlarmDoesNotWakeUntilItsExactBoundary()
    {
        var clock = new RealTimeClock();
        clock.Request(1, 0x21, 0x80);
        clock.Request(1, 0x50, 6);

        Assert.False(clock.AdvanceCycles(Gpl951xx.TimebaseHz - 1, sleeping: true));
        Assert.Equal(0, clock.Registers[0x40] & 2);
        Assert.True(clock.AdvanceCycles(1, sleeping: true));
        Assert.Equal(0x0b, clock.Registers[0x40] & 0x0b);
    }

    [Fact]
    public void StatusAcknowledgementClearsOnlyZeroBits()
    {
        var clock = new RealTimeClock();
        clock.AdvanceSeconds(1, sleeping: false);

        clock.Request(1, 0x40, 0xfe);

        Assert.Equal((byte)8, clock.Registers[0x40]);
    }

    [Fact]
    public void ResetPhasePreservesBatteryBackedCounterAndRegisters()
    {
        var clock = new RealTimeClock();
        clock.Request(1, 0x50, 6);
        clock.AdvanceCycles(12345, sleeping: false);
        ulong ticks = clock.Ticks;

        clock.ResetPhase();

        Assert.Equal(ticks, clock.Ticks);
        Assert.Equal((byte)6, clock.Registers[0x50]);
        Assert.Equal(0ul, clock.CycleRemainder);
    }

    [Fact]
    public void OversizedOfflineIntervalFailsWithoutMutatingCounter()
    {
        var clock = new RealTimeClock();
        clock.AdvanceSeconds(10, sleeping: false);
        ulong ticks = clock.Ticks;

        Assert.Throws<ArgumentOutOfRangeException>(() => clock.AdvanceSeconds(ulong.MaxValue, sleeping: false));
        Assert.Equal(ticks, clock.Ticks);
    }
}
