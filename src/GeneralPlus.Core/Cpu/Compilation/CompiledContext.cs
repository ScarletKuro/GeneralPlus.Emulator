// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu.Compilation;

/// <summary>
/// Byte offsets in the context block a compiled block reads and writes:
/// where state and memory are, where to start, and how it stopped.
/// Addresses are 32-bit: the layout serves 32-bit hosts such as WebAssembly,
/// and the CPU fills it only for them.
/// </summary>
public static class CompiledContext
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
    /// <summary>Entry stall of the first instruction, which depends on the code before the block.</summary>
    public const uint Stall0 = 28;
    /// <summary>Entry stall of the second instruction, which depends on the code before the block.</summary>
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
    /// <summary>Entry stall of the first instruction after the block's own taken jump, which empties the pipeline.</summary>
    public const uint LoopStall0 = 64;
    /// <summary>Entry stall of the second instruction after the block's own taken jump.</summary>
    public const uint LoopStall1 = 68;
    /// <summary>Set on exit: instructions of the iterations completed inside the call.</summary>
    public const uint Looped = 72;
    /// <summary>1 when compiled code may access registers itself: no diagnostics observe the bus.</summary>
    public const uint FastPaths = 76;
    /// <summary>Address of the queued-write buffer: entries of address, old value, value and captured word (16 bits each).</summary>
    public const uint Queue = 80;
    /// <summary>Queued writes in the buffer, in and out; C# applies them after every call.</summary>
    public const uint QueueCount = 84;
    /// <summary>Values of the block's stable registers for this call, one 32-bit slot each.</summary>
    public const uint Cache = 88;
    /// <summary>Slots at <see cref="Cache"/>: a block caches at most this many stable registers.</summary>
    public const int CacheSlots = 8;
    /// <summary>
    /// Address of the shift buffer shifted operations use: the FIQ, IRQ or
    /// normal one, as the interrupt state selects it. After the cache slots.
    /// </summary>
    public const uint ShiftBuffer = 120;
    /// <summary>Entries the queued-write buffer holds.</summary>
    public const int QueueCapacity = 512;
    /// <summary>Bytes of one queued-write entry.</summary>
    public const int QueueEntrySize = 8;
    /// <summary>Bytes of the context block; the queued-write buffer follows it.</summary>
    public const int Size = 128;
}
