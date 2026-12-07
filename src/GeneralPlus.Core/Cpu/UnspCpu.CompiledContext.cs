// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

public sealed partial class UnspCpu
{
    /// <summary>
    /// Byte offsets in the context block a compiled block reads and writes:
    /// where state and memory are, where to start, and how it stopped.
    /// Addresses are 32-bit: compiled code runs only under WebAssembly.
    /// </summary>
    private static class CompiledContext
    {
        /// <summary>Address of the CPU state; the registers come first.</summary>
        public const uint State = 0;
        /// <summary>Address of RAM and the boot ROM, as words.</summary>
        public const uint Ram = 4;
        /// <summary>Address of the flash image, or 0 when flash is not mapped directly.</summary>
        public const uint Flash = 8;
        /// <summary>The flash image's byte mask.</summary>
        public const uint FlashMask = 12;
        /// <summary>The instruction index to start at.</summary>
        public const uint Start = 16;
        /// <summary>Set on exit: the instruction the exit concerns, or the block length.</summary>
        public const uint ExitIndex = 20;
        /// <summary>Set on exit: the next program counter after a branch or the end of the block.</summary>
        public const uint NextPc = 24;
        /// <summary>Entry stalls of the first two instructions, which depend on the code before the block.</summary>
        public const uint Stall0 = 28;
        public const uint Stall1 = 32;
        /// <summary>Set on exit: the cycles of the last instruction run.</summary>
        public const uint LastCycles = 36;
        /// <summary>The CPU's pending cycles, in and out (64-bit).</summary>
        public const uint Pending = 40;
        /// <summary>
        /// The block may run again from its start while pending cycles stay
        /// below this (64-bit): the budget minus the block's maximum, as the
        /// run loop requires before a block.
        /// </summary>
        public const uint LoopLimit = 48;
        /// <summary>1 when the run loop would have nothing to do between iterations: no pending interrupt, clock change, stop or loop report.</summary>
        public const uint AllowLoop = 56;
        /// <summary>Instructions the call may complete before an iteration ends where loop observation would no longer be muted.</summary>
        public const uint InstructionLimit = 60;
        /// <summary>Entry stalls of the first two instructions after the block's own taken jump, which empties the pipeline.</summary>
        public const uint LoopStall0 = 64;
        public const uint LoopStall1 = 68;
        /// <summary>Set on exit: instructions of the iterations completed inside the call.</summary>
        public const uint Looped = 72;
        public const int Size = 80;
    }
}
