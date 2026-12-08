// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

public sealed partial class UnspCpu
{
    /// <summary>Why a compiled block returned.</summary>
    internal enum CompiledExit
    {
        /// <summary>It ran to the end of the block.</summary>
        Completed = 0,
        /// <summary>The instruction at the exit index needs C#: a memory access that is not direct.</summary>
        Interpret = 1,
        /// <summary>A jump at the exit index was taken forwards.</summary>
        ForwardBranch = 2,
        /// <summary>A jump at the exit index was taken backwards.</summary>
        BackwardBranch = 3,
        /// <summary>The block ran to its end at a goto back, which loop observation counts as a backward branch.</summary>
        CompletedBackward = 4,
    }
}
