// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.CompilerServices;

namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Which taken backward branches the run loop reports to the host for loop
/// fast-forward. A loop the host found not to be a fixed point is muted
/// for an interval of instructions, so tight loops that cannot be skipped
/// (a pixel transfer loop, for example) cost nothing per iteration. Each
/// further rejection of the same loop doubles its interval, up to a limit,
/// until the host accepts it again.
/// </summary>
/// <remarks>
/// Muting is only an optimization of observation: a target evicted by
/// another one in the same slot is simply reported again.
/// </remarks>
public sealed partial class UnspCpu
{
    // A power of two: compiled code finds a slot by masking (CompiledContext.MutedMask). Two busy
    // loops that share a slot are recorded again each time one displaces the other.
    private const int MutedLoopSlots = 1024;
    // Doublings of the interval: waiting longer has cost measured games next to no skips, and a loop recorded
    // every frame in vain costs more than its skipped iterations would save.
    private const int MaximumLoopBackoff = 7;

    // Pinned: compiled code reads them at addresses written once (EnsureCompiledMemory).
    private readonly uint[] _mutedLoopTargets = CreateMutedLoopTargets();
    private readonly ulong[] _mutedLoopUntil = GC.AllocateArray<ulong>(MutedLoopSlots, pinned: true);
    private readonly byte[] _mutedLoopRejections = new byte[MutedLoopSlots];

    /// <summary>
    /// Stop reporting backward branches to a target for <paramref name="interval"/>
    /// instructions, doubled for each earlier rejection since it was last accepted.
    /// </summary>
    internal void MuteLoop(uint target, ulong interval)
    {
        int slot = (int)(target % MutedLoopSlots);
        int rejections = _mutedLoopTargets[slot] == target ? _mutedLoopRejections[slot] : 0;
        _mutedLoopTargets[slot] = target;
        _mutedLoopUntil[slot] = InstructionCount + (interval << rejections);
        _mutedLoopRejections[slot] = (byte)Math.Min(rejections + 1, MaximumLoopBackoff);
    }

    /// <summary>The host accepted a loop: its next rejection waits only the base interval.</summary>
    internal void AcceptLoop(uint target)
    {
        int slot = (int)(target % MutedLoopSlots);
        if (_mutedLoopTargets[slot] == target)
        {
            _mutedLoopRejections[slot] = 0;
        }
    }

    internal void UnmuteLoops()
    {
        Array.Fill(_mutedLoopTargets, uint.MaxValue);
        Array.Clear(_mutedLoopRejections);
    }

    /// <summary>Whether backward branches to a target are muted: a loop recently found not to repeat.</summary>
    internal bool IsMutedLoop(uint target)
    {
        return IsLoopMuted(target);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsLoopMuted(uint target)
    {
        int slot = (int)(target % MutedLoopSlots);
        return _mutedLoopTargets[slot] == target && InstructionCount < _mutedLoopUntil[slot];
    }

    private static uint[] CreateMutedLoopTargets()
    {
        uint[] targets = GC.AllocateArray<uint>(MutedLoopSlots, pinned: true);
        Array.Fill(targets, uint.MaxValue);
        return targets;
    }
}
