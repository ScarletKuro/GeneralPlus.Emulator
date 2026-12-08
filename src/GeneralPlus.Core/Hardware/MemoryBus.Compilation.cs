// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;

namespace GeneralPlus.Core.Hardware;

/// <summary>
/// What compiled code may do with each hardware register itself, derived from
/// the register map's declarations (docs/WASM_RECOMPILER.md).
/// </summary>
public sealed partial class MemoryBus
{
    /// <inheritdoc/>
    public override bool Observed => AccessObserver is not null || RegisterAccessed is not null;

    /// <inheritdoc/>
    public override CompiledRegisterAccess CompiledAccess(uint address)
    {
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
        }
        if ((register.Timing & (RegisterTiming.WriteCompletesElapsedTime | RegisterTiming.WriteMovesEdges)) == 0)
        {
            if (register.Writer is null)
            {
                access |= CompiledRegisterAccess.PlainStore;
            }
            else if (register.QueuedCapture != 0)
            {
                access |= CompiledRegisterAccess.QueuedWrite;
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
    public override void ApplyQueuedWrite(uint address, ushort old, ushort value, ushort captured)
    {
        ref readonly RegisterMap.Entry register = ref Registers[address];
        uint capture = register.QueuedCapture;
        // The effect sees the captured register as it was when the word was written.
        ushort current = Memory[capture];
        Memory[capture] = captured;
        register.Writer!(address, old, value);
        Memory[capture] = current;
    }
}
