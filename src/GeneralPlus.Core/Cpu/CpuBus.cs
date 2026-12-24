// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu.Compilation;

namespace GeneralPlus.Core.Cpu;

/// <summary>
/// The memory the CPU reads and writes beyond the RAM and code it maps
/// directly: hardware registers, video windows and anything unmapped.
/// </summary>
/// <remarks>
/// The machine's <see cref="Chips.Gpl951.MemoryBus"/> derives from it; CPU tests
/// supply plain word arrays or recording buses. An abstract class rather than
/// an interface or delegates: under WebAssembly a virtual call is the cheapest
/// of the three.
/// </remarks>
public abstract class CpuBus
{
    /// <summary>Reads a 16-bit word, applying any read side effects of the addressed device.</summary>
    /// <param name="address">22-bit word address.</param>
    /// <returns>The word at <paramref name="address"/>.</returns>
    public abstract ushort Read(uint address);

    /// <summary>Writes a 16-bit word, applying any write side effects of the addressed device.</summary>
    /// <param name="address">22-bit word address.</param>
    /// <param name="value">Word to write.</param>
    public abstract void Write(uint address, ushort value);

    /// <summary>Whether diagnostics observe accesses now, so compiled code must not access registers itself.</summary>
    public virtual bool Observed => true;

    /// <summary>How compiled code may access the register at <paramref name="address"/>; see <see cref="CompiledRegisterAccess"/>.</summary>
    public virtual CompiledRegisterAccess CompiledAccess(uint address) => CompiledRegisterAccess.None;

    /// <summary>
    /// Whether every <see cref="CompiledRegisterAccess.ZeroWhileIdle"/> register reads zero until the
    /// next register write. A stored value, as it is read on every entry to compiled code; false is always correct.
    /// </summary>
    public bool IdleReadsZero { get; protected internal set; }

    /// <summary>For a <see cref="CompiledRegisterAccess.QueuedWrite"/> register: the register whose word its effect captures.</summary>
    public virtual uint QueuedWriteCapture(uint address) => throw new NotSupportedException();

    /// <summary>The current value of a <see cref="CompiledRegisterAccess.StableRead"/> register, without side effects or diagnostics.</summary>
    public virtual ushort PeekStable(uint address) => throw new NotSupportedException();

    /// <summary>Runs the effects of queued writes, in order, as they would have run when each word was written.</summary>
    public virtual void ApplyQueuedWrites(ReadOnlySpan<QueuedWrite> writes) => throw new NotSupportedException();
}
