// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

internal sealed partial class LoopValueFlow
{
    /// <summary>How a 16-bit value depends on the counter words, compared between iterations.</summary>
    /// <param name="Mask">Bits that may differ between iterations; zero for a value identical in every iteration.</param>
    /// <param name="Counter">
    /// One more than the address of the counter word whose starting value the
    /// value equals plus an iteration-independent constant; zero otherwise.
    /// </param>
    private readonly record struct Flow(ushort Mask, uint Counter)
    {
        /// <summary>Identical in every iteration.</summary>
        public static Flow Clean => default;

        /// <summary>May differ between iterations in any way.</summary>
        public static Flow Varies => new(0xffff, 0);

        /// <summary>The starting value of a counter word plus a constant.</summary>
        public static Flow Of(uint counter) => new(0xffff, counter + 1);

        public bool IsClean => Mask == 0;

        public bool IsCounter => Counter != 0;
    }
}
