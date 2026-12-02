// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

public sealed partial class UnspCpu
{
    /// <summary>A straight run of instructions from read-only code, decoded once.</summary>
    private sealed class DecodedBlock
    {
        /// <summary>Marks an address where no block can start.</summary>
        public static readonly DecodedBlock None = new(uint.MaxValue, [], [0], 0);

        public DecodedBlock(uint start, DecodedInstruction[] instructions, int[] remainingMaximumCycles, ulong romInstruction)
        {
            Start = start;
            Instructions = instructions;
            RemainingMaximumCycles = remainingMaximumCycles;
            RomInstruction = romInstruction;
        }

        public uint Start { get; }

        public DecodedInstruction[] Instructions { get; }

        /// <summary>
        /// The most cycles the instructions from each index to the end can take,
        /// entry stalls and a taken final branch included; index 0 covers the block.
        /// </summary>
        public int[] RemainingMaximumCycles { get; }

        public int MaximumCycles => RemainingMaximumCycles[0];

        /// <summary>1 when the block is game code (0x9000 and above), 0 in the boot ROM.</summary>
        public ulong RomInstruction { get; }
    }
}
