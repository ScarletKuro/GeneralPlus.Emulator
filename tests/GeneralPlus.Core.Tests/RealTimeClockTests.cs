// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl951;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class RealTimeClockTests
{
    [Fact]
    public void SplitCycleAdvancementPreservesFractionalPhase()
    {
        var clock = new RealTimeClock();

        clock.AdvanceCycles(Gpl951xx.TimebaseHz / 3, sleeping: false);
        clock.AdvanceCycles(Gpl951xx.TimebaseHz - (Gpl951xx.TimebaseHz / 3), sleeping: false);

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

    private const ulong LastCount = (1UL << 48) - 1;

    private static RealTimeClock ClockAt(ulong count)
    {
        var clock = new RealTimeClock();
        for (int i = 0; i < 6; i++)
        {
            clock.Request(1, (byte)(0x10 + i), (byte)(count >> (i * 8)));
        }
        return clock;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheCounterStartsOverAfterItsLastValue(bool offline)
    {
        RealTimeClock clock = ClockAt(LastCount);
        ulong predicted = clock.TicksAfter(Gpl951xx.TimebaseHz);

        if (offline)
        {
            clock.AdvanceSeconds(1, sleeping: false);
        }
        else
        {
            clock.AdvanceCycles(Gpl951xx.TimebaseHz, sleeping: false);
        }

        Assert.Equal(RealTimeClock.TicksPerSecond - 1, clock.Ticks);
        Assert.Equal(clock.Ticks, predicted);
        Assert.Equal(9, clock.Registers[0x40]);
    }

    [Fact]
    public void AnAlarmBeyondTheLastValueIsReachedAtItsExactTick()
    {
        RealTimeClock clock = ClockAt(LastCount - 9);
        clock.Request(1, 0x20, 5);
        ulong cycles = clock.CyclesUntilCount(5);

        Assert.Equal(clock.CyclesUntilTicks(15), cycles);
        clock.AdvanceCycles(cycles - 1, sleeping: false);
        Assert.Equal(0, clock.Registers[0x40] & 2);
        clock.AdvanceCycles(1, sleeping: false);
        Assert.Equal(5ul, clock.Ticks);
        Assert.Equal(2, clock.Registers[0x40] & 2);
    }

    [Fact]
    public void ACountSavedPastTheLastValueContinuesFromWhereItsRegistersStood()
    {
        byte[] saved = new RealTimeClock().ExportPersistentState();
        BinaryPrimitives.WriteUInt64LittleEndian(saved.AsSpan(256), (1UL << 48) + 7);
        var clock = new RealTimeClock();

        clock.ImportPersistentState(saved);
        clock.AdvanceSeconds(1, sleeping: false);

        Assert.Equal(RealTimeClock.TicksPerSecond + 7, clock.Ticks);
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
