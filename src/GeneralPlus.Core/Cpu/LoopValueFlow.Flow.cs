// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

internal sealed partial class LoopValueFlow
{
    /// <summary>How a value relates to a changed word's starting value.</summary>
    private enum FlowKind : byte
    {
        /// <summary>Unrelated: clean, or varying in the bits of the mask.</summary>
        None,

        /// <summary>The word's starting value itself, which a counter and a toggle both continue.</summary>
        Start,

        /// <summary>The word's starting value plus an iteration-independent constant.</summary>
        Counter,

        /// <summary>The word's starting value exclusive-or an iteration-independent constant.</summary>
        Toggle
    }

    /// <summary>How a 16-bit value depends on the changed words, compared between iterations.</summary>
    /// <param name="Mask">Bits that may differ between iterations; zero for a value identical in every iteration.</param>
    /// <param name="Word">One more than the address of the changed word the value derives from (<paramref name="Kind"/>); zero otherwise.</param>
    /// <param name="Kind">How the value derives from that word.</param>
    private readonly record struct Flow(ushort Mask, uint Word, FlowKind Kind)
    {
        /// <summary>Identical in every iteration.</summary>
        public static Flow Clean => default;

        /// <summary>May differ between iterations in any way.</summary>
        public static Flow Varies => new(0xffff, 0, FlowKind.None);

        /// <summary>May differ between iterations in the given bits only.</summary>
        public static Flow VariesIn(ushort mask) => new(mask, 0, FlowKind.None);

        /// <summary>The starting value of a changed word.</summary>
        public static Flow StartOf(uint word) => new(0xffff, word + 1, FlowKind.Start);

        /// <summary>The starting value of a changed word plus a constant.</summary>
        public static Flow CounterOf(uint word) => new(0xffff, word + 1, FlowKind.Counter);

        /// <summary>The starting value of a changed word, which toggles <paramref name="mask"/> each iteration, exclusive-or a constant.</summary>
        public static Flow ToggleOf(uint word, ushort mask) => new(mask, word + 1, FlowKind.Toggle);

        public bool IsClean => Mask == 0;

        /// <summary>Whether adding or subtracting a clean value keeps the value a counter of its word.</summary>
        public bool Counts => Kind is FlowKind.Start or FlowKind.Counter;

        /// <summary>Whether an exclusive-or with a clean value keeps the value a toggle of its word.</summary>
        public bool Toggles => Kind is FlowKind.Start or FlowKind.Toggle;
    }
}
