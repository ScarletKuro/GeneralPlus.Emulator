// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class LoopComparisonTests
{
    [Theory]
    [InlineData(0, 100, 1, 99)]
    [InlineData(100, 0, 0xffff, 99)] // counting down to zero
    [InlineData(0, 100, 7, 14)]
    [InlineData(0xfff0, 0x4000, 1, 15)] // wraps first
    public void CountsTheIterationsBeforeAFlagChanges(int counter, int limit, int step, long expected)
    {
        Assert.Equal(expected, new LoopComparison(0, (ushort)counter, (ushort)limit).IterationsWithSameFlags(leftMoves: true, (ushort)step));
    }

    [Fact]
    public void FlagsStayTheSameForEveryCountedIteration()
    {
        var random = new Random(162);
        ushort[] edges = [0, 1, 0x7fff, 0x8000, 0x8001, 0xffff];
        for (int run = 0; run < 20_000; run++)
        {
            ushort left = Value();
            ushort right = random.Next(4) == 0 ? (ushort)(left + random.Next(-3, 4)) : Value();
            ushort step = random.Next(2) == 0 ? (ushort)random.Next(1, 9) : Value();
            bool leftMoves = random.Next(2) == 0;
            if (random.Next(3) == 0)
            {
                step = (ushort)-step;
            }
            if (step == 0)
            {
                continue;
            }
            long iterations = new LoopComparison(0, left, right).IterationsWithSameFlags(leftMoves, step);
            var expected = Flags(left, right);
            for (long iteration = 1; iteration <= iterations; iteration++)
            {
                ushort moved = (ushort)((leftMoves ? left : right) + (iteration * step));
                var flags = leftMoves ? Flags(moved, right) : Flags(left, moved);
                Assert.True(expected == flags, $"{left:x4} - {right:x4}, step {step:x4}, left moves {leftMoves}: iteration {iteration} of {iterations}");
            }
        }

        ushort Value() => random.Next(3) == 0 ? edges[random.Next(edges.Length)] : (ushort)random.Next(0x10000);
    }

    private static (bool Carry, bool Zero, bool Negative, bool Sign) Flags(ushort left, ushort right)
    {
        return (left >= right, left == right, (short)(left - right) < 0, (short)left < (short)right);
    }
}
