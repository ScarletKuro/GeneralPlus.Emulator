// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.CompilerServices;

namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Which taken backward branches the run loop reports to the host for loop
/// fast-forward. A loop the host found not to be a fixed point is muted
/// until a given instruction count, so tight loops that cannot be skipped
/// (a pixel transfer loop, for example) cost nothing per iteration.
/// </summary>
/// <remarks>
/// Muting is only an optimization of observation: a target evicted by
/// another one in the same slot is simply reported again.
/// </remarks>
public sealed partial class UnspCpu
{
    private const int MutedLoopSlots = 64;

    private readonly uint[] _mutedLoopTargets = CreateMutedLoopTargets();
    private readonly ulong[] _mutedLoopUntil = new ulong[MutedLoopSlots];

    /// <summary>Stop reporting backward branches to a target until <see cref="InstructionCount"/> reaches a value.</summary>
    internal void MuteLoop(uint target, ulong untilInstruction)
    {
        int slot = (int)(target % MutedLoopSlots);
        _mutedLoopTargets[slot] = target;
        _mutedLoopUntil[slot] = untilInstruction;
    }

    internal void UnmuteLoops()
    {
        Array.Fill(_mutedLoopTargets, uint.MaxValue);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsLoopMuted(uint target)
    {
        int slot = (int)(target % MutedLoopSlots);
        return _mutedLoopTargets[slot] == target && InstructionCount < _mutedLoopUntil[slot];
    }

    private static uint[] CreateMutedLoopTargets()
    {
        var targets = new uint[MutedLoopSlots];
        Array.Fill(targets, uint.MaxValue);
        return targets;
    }
}
