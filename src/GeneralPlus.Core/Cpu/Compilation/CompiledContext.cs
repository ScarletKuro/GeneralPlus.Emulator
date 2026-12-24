// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu.Compilation;

/// <summary>
/// Byte offsets in the context block a compiled block reads and writes:
/// where state and memory are, where to start, and how it stopped.
/// </summary>
/// <remarks>
/// Addresses take 8-byte slots holding a native pointer, so the layout serves
/// 32-bit hosts such as WebAssembly (which read the low half) and 64-bit
/// hosts alike. They come first, then the 64-bit values, then the 32-bit
/// ones, so every slot is aligned to its size.
/// </remarks>
public static class CompiledContext
{
    /// <summary>Address of the CPU state; the registers come first.</summary>
    public const uint State = 0;
    /// <summary>Address of RAM and the boot ROM, as words.</summary>
    public const uint Ram = 8;
    /// <summary>Address of the flash image, or 0 when flash is not mapped directly.</summary>
    public const uint Flash = 16;
    /// <summary>Address of the queued-write buffer: entries of address, old value, value and captured word (16 bits each).</summary>
    public const uint Queue = 24;
    /// <summary>
    /// Address of the shift buffer shifted operations use: the FIQ, IRQ or
    /// normal one, as the interrupt state selects it.
    /// </summary>
    public const uint ShiftBuffer = 32;
    /// <summary>Address of the CPU's chain table (<see cref="ChainTable"/>).</summary>
    public const uint ChainTable = 40;
    /// <summary>
    /// Address of the muted-loop targets (32-bit addresses), indexed by
    /// target and <see cref="MutedMask"/>: the run loop does not report a
    /// backward branch to a muted target while the instruction count is
    /// below the slot's end in <see cref="MutedUntil"/>.
    /// </summary>
    public const uint MutedTargets = 48;
    /// <summary>Address of the muted loops' ends, instruction counts (64-bit) by slot.</summary>
    public const uint MutedUntil = 56;

    /// <summary>The CPU's pending cycles, in and out (64-bit).</summary>
    public const uint Pending = 64;
    /// <summary>
    /// The block may run again from its start while pending cycles stay
    /// below this (64-bit): the budget minus the block's maximum, as the
    /// run loop requires before a block.
    /// </summary>
    public const uint LoopLimit = 72;
    /// <summary>Pending cycles at which the host must be called (64-bit): chaining needs a successor's maximum below it.</summary>
    public const uint EventBudget = 80;
    /// <summary>
    /// Instructions the CPU completed before the call (64-bit), but those
    /// of blocks the call left by chaining, which are in
    /// <see cref="ChainedInstructions"/>: compared with <see cref="MutedUntil"/>.
    /// </summary>
    public const uint InstructionBase = 88;

    /// <summary>The flash image's byte mask.</summary>
    public const uint FlashMask = 96;
    /// <summary>The instruction index to start at.</summary>
    public const uint Start = 100;
    /// <summary>Set on exit: the instruction the exit concerns, or the block length.</summary>
    public const uint ExitIndex = 104;
    /// <summary>Set on exit: the next program counter after a branch or the end of the block.</summary>
    public const uint NextPc = 108;
    /// <summary>Entry stall of the first instruction, which depends on the code before the block.</summary>
    public const uint Stall0 = 112;
    /// <summary>Entry stall of the second instruction, which depends on the code before the block.</summary>
    public const uint Stall1 = 116;
    /// <summary>Set on exit: the cycles of the last instruction run.</summary>
    public const uint LastCycles = 120;
    /// <summary>1 when the run loop would have nothing to do between iterations: no pending interrupt, clock change or stop; <see cref="InstructionLimit"/> bounds them by loop reports.</summary>
    public const uint AllowLoop = 124;
    /// <summary>Instructions the current block may complete in the call before an iteration ends where loop observation would no longer be muted; 0 when its start is not muted.</summary>
    public const uint InstructionLimit = 128;
    /// <summary>Entry stall of the first instruction after the block's own taken jump, which empties the pipeline.</summary>
    public const uint LoopStall0 = 132;
    /// <summary>Entry stall of the second instruction after the block's own taken jump.</summary>
    public const uint LoopStall1 = 136;
    /// <summary>Set on exit: instructions of the iterations completed inside the call.</summary>
    public const uint Looped = 140;
    /// <summary>1 when compiled code may access registers itself: no diagnostics observe the bus.</summary>
    public const uint FastPaths = 144;
    /// <summary>Queued writes in the buffer, in and out; C# applies them after every call.</summary>
    public const uint QueueCount = 148;
    /// <summary>
    /// Pipeline hazards of the instruction before the current block's entry,
    /// in and out: they decide the stall of a one-instruction block's
    /// successor. Zero after the block's own taken jump.
    /// </summary>
    public const uint EntryPrevious = 152;
    /// <summary>The chain table's entry index mask: entries minus one.</summary>
    public const uint ChainMask = 156;
    /// <summary>The current block's <see cref="ChainTable.Block"/> number, in and out: the block an exit concerns.</summary>
    public const uint CurrentBlock = 160;
    /// <summary>1 when the current block is game code, in and out (<see cref="ChainTable.Flags"/>).</summary>
    public const uint CurrentRom = 164;
    /// <summary>Instructions completed in blocks the call left by chaining, in and out.</summary>
    public const uint ChainedInstructions = 168;
    /// <summary>Of <see cref="ChainedInstructions"/>, those in game code.</summary>
    public const uint ChainedRomInstructions = 172;
    /// <summary>1 when the run loop reports backward branches: they then end a chain.</summary>
    public const uint ObserveLoops = 176;
    /// <summary>
    /// 1 when the run loop would do nothing between blocks but start the next:
    /// no pending interrupt, clock change or stop, and blocks allowed. Chaining
    /// further needs the next block compiled and within the event budget.
    /// </summary>
    public const uint AllowChain = 180;
    /// <summary>The muted-loop slot mask: slots minus one, a power of two.</summary>
    public const uint MutedMask = 184;
    /// <summary>Values of the block's stable registers for this call, one 32-bit slot each.</summary>
    public const uint Cache = 188;
    /// <summary>Slots at <see cref="Cache"/>: a block caches at most this many stable registers.</summary>
    public const int CacheSlots = 8;

    /// <summary>1 when <see cref="CompiledRegisterAccess.ZeroWhileIdle"/> registers read zero for this call.</summary>
    public const uint IdleReadsZero = 220;

    /// <summary>Entries the queued-write buffer holds.</summary>
    public const int QueueCapacity = 512;
    /// <summary>Bytes of one queued-write entry.</summary>
    public const int QueueEntrySize = 8;
    /// <summary>Bytes of the context block (8-byte aligned); the queued-write buffer follows it.</summary>
    public const int Size = 224;
}
