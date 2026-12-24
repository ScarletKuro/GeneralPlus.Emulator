// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu.Compilation;

/// <summary>
/// A block being compiled beside the emulation (<see cref="BlockCompiler.Begin"/>). The CPU
/// interprets the block until it is ready, and abandons the compilation if the block is
/// discarded first.
/// </summary>
public abstract class BlockCompilation
{
    /// <summary>Whether the compilation has ended, with a function or in failure.</summary>
    public abstract bool IsCompleted { get; }

    /// <summary>Installs the completed function; returns a handle for <see cref="BlockCompiler.Run"/>. Called once, by the CPU's thread.</summary>
    /// <param name="cachedRegisters">The stable registers whose values the CPU supplies per call, by cache slot.</param>
    /// <exception cref="Exception">The compilation failed: the CPU then interprets the block.</exception>
    public abstract int Install(out uint[] cachedRegisters);

    /// <summary>The block was discarded: the result is never installed, so work not yet started should be skipped.</summary>
    public abstract void Abandon();
}
