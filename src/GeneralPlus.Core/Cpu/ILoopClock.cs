// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>A hardware clock that a waiting loop reads, as far as it can be predicted.</summary>
internal interface ILoopClock
{
    /// <summary>The clock's count once the given number of CPU cycles, pending ones included, has passed.</summary>
    ulong CountAfter(long cycles);

    /// <summary>The fewest CPU cycles, pending ones included, after which the clock reaches a count.</summary>
    long CyclesUntil(ulong count);
}
