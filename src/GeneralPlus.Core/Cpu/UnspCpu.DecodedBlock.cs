// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu.Compilation;

namespace GeneralPlus.Core.Cpu;

public sealed partial class UnspCpu
{
    /// <summary>A straight run of instructions, decoded once and discarded when the code changes.</summary>
    private sealed class DecodedBlock
    {
        public const int NotCompiled = -1;
        public const int Uncompilable = -2;

        // Shared by every empty block: they run no instructions.
        private static readonly int[] NoCycles = [0];

        public DecodedBlock(uint start, DecodedInstruction[] instructions, int[] remainingMaximumCycles, ulong romInstruction)
        {
            Start = start;
            Instructions = instructions;
            RemainingMaximumCycles = remainingMaximumCycles;
            RomInstruction = romInstruction;
        }

        /// <summary>An address where no block can start: in RAM, or at an instruction blocks cannot hold.</summary>
        public static DecodedBlock Empty(uint start)
        {
            return new DecodedBlock(start, [], NoCycles, 0);
        }

        public uint Start { get; }

        public DecodedInstruction[] Instructions { get; }

        /// <summary>
        /// The most cycles the instructions from each index to the end can take,
        /// entry stalls and a taken branch included; index 0 covers the block.
        /// </summary>
        public int[] RemainingMaximumCycles { get; }

        public int MaximumCycles => RemainingMaximumCycles[0];

        /// <summary>1 when the block is game code (in the flash window), 0 in the boot ROM.</summary>
        public ulong RomInstruction { get; }

        /// <summary>Runs counted towards compiling the block (only with a compiled-code host).</summary>
        public int Executions;

        /// <summary>The compiled function's handle, <see cref="NotCompiled"/> or <see cref="Uncompilable"/>.</summary>
        public int Compiled = NotCompiled;

        /// <summary>The compilation the block waits for, interpreted meanwhile.</summary>
        public BlockCompilation? Compilation;

        /// <summary>For a compiled block: its number in the chain table and in <see cref="CompiledContext.CurrentBlock"/>; -1 otherwise.</summary>
        public int Number = -1;

        /// <summary>For a compiled block: each instruction's address, then the fall-through address.</summary>
        public uint[]? Addresses;

        /// <summary>For a compiled block: the stable registers whose values C# supplies per call, by cache slot.</summary>
        public uint[]? CachedRegisters;

        /// <summary>Compiled runs so far, counted until the exit review, and their exits to C#.</summary>
        public int CompiledRuns;

        public int CompiledExits;

        /// <summary>Instructions the generated code ran in those runs.</summary>
        public long CompiledInstructions;

        /// <summary>Interpreted runs left before a block that failed a review is reviewed again.</summary>
        public int Resting;

        /// <summary>Reviews the block failed: each makes the next rest twice as long.</summary>
        public int FailedReviews;
    }
}
