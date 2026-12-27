// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Diagnostics.Debugging;
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

public sealed class MemorySearchTests
{
    [Fact]
    public void EachSearchComparesWithTheOneBefore()
    {
        Gpl951xx machine = TestMachine.Create();
        ushort[] memory = machine.Bus.Memory;
        memory[0x300] = 100;
        memory[0x301] = 100;
        memory[0x302] = 100;
        var search = new MemorySearch(machine);
        search.Start();
        Assert.Equal((int)machine.Cpu.Layout.RamEnd, search.Count);
        search.Keep((_, now) => now == 100);
        Assert.Equal([0x300u, 0x301u, 0x302u], search.Matches().Select(match => match.Address));

        memory[0x300] = 99;
        memory[0x301] = 101;
        // Words outside the search stay outside.
        memory[0x303] = 99;
        search.Keep((before, now) => MemorySearch.Change(before, now) == -1);
        Assert.Equal(new MemoryMatch(0x300, 99, 99), Assert.Single(search.Matches()));

        memory[0x300] = 98;
        Assert.Equal(new MemoryMatch(0x300, 99, 98), Assert.Single(search.Matches()));

        search.Undo();
        Assert.Equal(3, search.Count);
        Assert.Contains(new MemoryMatch(0x300, 100, 98), search.Matches());
        search.Undo();
        Assert.Throws<InvalidOperationException>(search.Undo);
    }

    [Theory]
    [InlineData(0, 0xffff, -1)]
    [InlineData(0xffff, 0, 1)]
    [InlineData(0x7fff, 0x8000, 1)]
    [InlineData(5, 5, 0)]
    public void ChangesCountAcrossTheEndsOfAWord(int before, int now, int change)
    {
        Assert.Equal(change, MemorySearch.Change((ushort)before, (ushort)now));
    }

    [Fact]
    public void ARangeLimitsTheSearch()
    {
        Gpl951xx machine = TestMachine.Create();
        var search = new MemorySearch(machine);
        Assert.Throws<InvalidOperationException>(() => search.Count);
        search.Start(0x400, 16);
        Assert.Equal(Enumerable.Range(0x400, 16).Select(address => (uint)address), search.Matches().Select(match => match.Address));
        Assert.Throws<ArgumentOutOfRangeException>(() => search.Start(0x3fffff, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => search.Start(0, 0));
        Assert.Equal(16, search.Count);
    }
}
