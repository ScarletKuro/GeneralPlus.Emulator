// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu.Compilation;

/// <summary>
/// Compiles decoded blocks to host code and runs it (docs/RECOMPILER.md).
/// Core knows no code format: implementations live in their own projects, and
/// without one the CPU interprets everything.
/// </summary>
/// <remarks>
/// Generated code takes the address of a context block laid out as
/// <see cref="CompiledContext"/> and returns a <see cref="CompiledExit"/>; it
/// reads and writes the CPU state and memory as <see cref="UnspArchitecture"/>
/// describes. Each CPU owns its context block, pinned for its lifetime. An abstract class rather than an interface: <see cref="Run"/> is
/// on the hot path, and under WebAssembly a virtual call is cheaper than an
/// interface call.
/// </remarks>
public abstract class BlockCompiler
{
    /// <summary>
    /// Runs of a block before it is compiled: rarely run code is not worth
    /// the cost of compiling it, which differs between backends.
    /// </summary>
    public virtual int CompileThreshold => 64;

    /// <summary>
    /// Whether a block is worth compiling. Asked before the block's addresses
    /// are worked out, which reads guest code.
    /// </summary>
    public abstract bool CanCompile(ReadOnlySpan<BlockInstruction> instructions);

    /// <summary>Compiles and installs a block; returns a handle for <see cref="Run"/>.</summary>
    /// <param name="instructions">The block's instructions, as the decoder resolved them.</param>
    /// <param name="addresses">Each instruction's address, then the fall-through address.</param>
    /// <param name="bus">The bus the block runs on, for how compiled code may access its registers.</param>
    /// <param name="layout">Where the chip places the memory compiled code accesses directly.</param>
    /// <param name="cachedRegisters">The stable registers whose values the CPU supplies per call, by cache slot.</param>
    /// <exception cref="Exception">Any failure: the CPU then interprets the block.</exception>
    public abstract int Compile(BlockInstruction[] instructions, uint[] addresses, CpuBus bus, UnspMemoryLayout layout,
        out uint[] cachedRegisters);

    /// <summary>Starts compiling a block beside the emulation, or returns null where <see cref="Compile"/> is to do it at once.</summary>
    /// <param name="instructions">The block's instructions, as the decoder resolved them.</param>
    /// <param name="addresses">Each instruction's address, then the fall-through address.</param>
    /// <param name="bus">The bus the block runs on; only its register declarations, which do not change, may be read from another thread.</param>
    /// <param name="layout">Where the chip places the memory compiled code accesses directly.</param>
    public virtual BlockCompilation? Begin(BlockInstruction[] instructions, uint[] addresses, CpuBus bus, UnspMemoryLayout layout) => null;

    /// <summary>Releases a compiled function: its handle may be reused by a later <see cref="Compile"/>.</summary>
    public abstract void Release(int function);

    /// <summary>
    /// Runs a compiled function on the context block at <paramref name="context"/>,
    /// and the functions of the blocks it chains into (<see cref="ChainTable"/>);
    /// returns the <see cref="CompiledExit"/> of the block it ended in, which
    /// it reports in <see cref="CompiledContext.CurrentBlock"/>.
    /// </summary>
    /// <remarks>Generated code neither allocates nor calls managed code, and every call is bounded.</remarks>
    public abstract int Run(int function, nint context);
}
