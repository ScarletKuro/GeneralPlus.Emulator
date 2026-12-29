// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class DacTimingTests
{
    // Timer G from the 48 MHz system clock, divided by 2, preload 0xf448:
    // 3000 counts, one overflow every 6000 master ticks.
    private const ulong Overflow = 6000;

    [Fact]
    public void OverflowThatOnlyPlaysAValueIsNoEdge()
    {
        Gpl951xx machine = CreateMachine(values: 10, threshold: 4, refill: true);
        machine.Advance(Overflow);
        Assert.Equal(0x8000, machine.Bus.Memory[0x78e0] & 0x8000);
        Assert.Equal(0, machine.Bus.Memory[0x78f0] & 0x8000);

        // Nine values remain: the fifth overflow from here leaves four, the
        // threshold, and sets the refill flag.
        Assert.Equal(5 * Overflow, machine.TicksUntilNextVisibleEvent());

        machine.Advance((5 * Overflow) - 1);
        Assert.Equal(0, machine.Bus.Memory[0x78f0] & 0x8000);
        Assert.Equal(1ul, machine.TicksUntilNextVisibleEvent());
        machine.Advance(1);
        Assert.Equal(0x8000, machine.Bus.Memory[0x78f0] & 0x8000);
    }

    [Fact]
    public void WithoutRefillNoDacOverflowIsAnEdgeOnceTheTimerFlagIsSet()
    {
        Gpl951xx machine = CreateMachine(values: 10, threshold: 4, refill: false);
        Assert.Equal(Overflow, machine.TicksUntilNextVisibleEvent());
        machine.Advance(Overflow);

        Assert.True(machine.TicksUntilNextVisibleEvent() > 20 * Overflow);
    }

    [Fact]
    public void ClearingTheRefillFlagAtOrBelowTheThresholdMakesTheNextOverflowAnEdge()
    {
        Gpl951xx machine = CreateMachine(values: 6, threshold: 4, refill: true);
        machine.Advance(2 * Overflow);
        Assert.Equal(0x8000, machine.Bus.Memory[0x78f0] & 0x8000);
        Assert.True(machine.TicksUntilNextVisibleEvent() > 20 * Overflow);

        machine.Bus.Write(0x78f0, 0x6800);

        Assert.Equal(Overflow, machine.TicksUntilNextVisibleEvent());
    }

    [Fact]
    public void DacStatusCountsValuesPlayedWithoutAnEdge()
    {
        Gpl951xx machine = CreateMachine(values: 10, threshold: 2, refill: true);
        machine.Advance(3 * Overflow);

        Assert.Equal(7, machine.Bus.Read(0x78f2) & 15);
    }

    [Fact]
    public void CatchingUpASpanMixesEachSampleWithTheValueCurrentAtItsTime()
    {
        Gpl951xx batched = CreateMachine(values: 12, threshold: 2, refill: true);
        Gpl951xx stepped = CreateMachine(values: 12, threshold: 2, refill: true);

        batched.Advance((15 * Overflow) + 500);
        for (int step = 0; step < 181; step++)
        {
            stepped.Advance(500);
        }

        Assert.Equal(stepped.Cycles, batched.Cycles);
        Assert.Equal(stepped.Audio, batched.Audio);
        Assert.Equal(stepped.Bus.Memory, batched.Bus.Memory);
        for (int value = 1; value <= 12; value++)
        {
            Assert.Contains((short)(value * 0x100), batched.Audio);
        }
    }

    private static Gpl951xx CreateMachine(int values, int threshold, bool refill)
    {
        Gpl951xx machine = SyntheticMachine.Create();
        machine.Bus.Write(0x78f0, refill ? (ushort)0x6800 : (ushort)0x2800);
        for (int value = 1; value <= values; value++)
        {
            machine.Bus.Write(0x78f1, (ushort)(value * 0x100));
        }
        machine.Bus.Write(0x78f2, (ushort)(threshold << 4));
        machine.Bus.Write(0x78e2, 0xf448);
        machine.Bus.Write(0x78e0, 0x2060);
        return machine;
    }
}
