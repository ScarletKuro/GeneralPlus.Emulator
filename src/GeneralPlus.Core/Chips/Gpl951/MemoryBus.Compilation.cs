// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Chips.Gpl951;

/// <summary>
/// What compiled code may do with each hardware register itself, derived from
/// the register map's declarations (docs/RECOMPILER.md).
/// </summary>
public sealed partial class MemoryBus
{
    /// <inheritdoc/>
    public override bool Observed => AccessObserver is not null || RegisterAccessed is not null;

    /// <summary>The sound channel status, one bit per playing channel.</summary>
    internal const uint SoundStatusRegister = 0x7b8f;

    /// <inheritdoc/>
    public override CompiledRegisterAccess CompiledAccess(uint address)
    {
        if (address == SoundStatusRegister)
        {
            return CompiledRegisterAccess.ZeroWhileIdle;
        }
        // Hardware registers only: the palette and sprite windows are banked.
        if (address - RegisterMap.First > RegisterMap.Last - RegisterMap.First || address is >= 0x7300 and < 0x7800)
        {
            return CompiledRegisterAccess.None;
        }
        ref readonly RegisterMap.Entry register = ref Registers[address];
        if (!register.Declared)
        {
            return CompiledRegisterAccess.None;
        }
        CompiledRegisterAccess access = CompiledRegisterAccess.None;
        if ((register.Timing & RegisterTiming.ReadsCurrentTime) == 0)
        {
            access |= CompiledRegisterAccess.StableRead;
            if (register.Reader is null)
            {
                access |= CompiledRegisterAccess.PlainRead;
            }
        }
        if ((register.Timing & (RegisterTiming.WriteCompletesElapsedTime | RegisterTiming.WriteMovesEdges)) == 0)
        {
            if (register.QueuedWriter is not null)
            {
                access |= CompiledRegisterAccess.QueuedWrite;
            }
            else if (register.Writer is null)
            {
                access |= CompiledRegisterAccess.PlainStore;
            }
        }
        return access;
    }

    /// <inheritdoc/>
    public override uint QueuedWriteCapture(uint address)
    {
        return Registers[address].QueuedCapture;
    }

    /// <inheritdoc/>
    public override ushort PeekStable(uint address)
    {
        ref readonly RegisterMap.Entry register = ref Registers[address];
        return register.Reader is { } reader ? reader(address) : Memory[address];
    }

    /// <inheritdoc/>
    public override void ApplyQueuedWrites(ReadOnlySpan<QueuedWrite> writes)
    {
        // Consecutive writes to one register reach its writer together.
        int start = 0;
        while (start < writes.Length)
        {
            ushort address = writes[start].Address;
            int end = start + 1;
            while (end < writes.Length && writes[end].Address == address)
            {
                end++;
            }
            Registers[address].QueuedWriter!(writes[start..end]);
            start = end;
        }
    }
}
