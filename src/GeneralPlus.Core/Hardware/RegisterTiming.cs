// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Hardware;

/// <summary>
/// How a register access relates to machine time. Peripherals change state
/// only at edges, and the CPU runs ahead of machine time between them, so
/// each register declares which accesses must first bring time up to date.
/// </summary>
[Flags]
public enum RegisterTiming : byte
{
    /// <summary>Reads are side-effect free and change only at edges; writes do not depend on time.</summary>
    None = 0,

    /// <summary>Reads see time-dependent contents or have side effects: machine time is updated first.</summary>
    ReadsCurrentTime = 1,

    /// <summary>Writes end state accumulated under the old value: peripherals catch up first.</summary>
    WriteCompletesElapsedTime = 2,

    /// <summary>Writes can change interrupt lines or move the next edge: both are re-evaluated after.</summary>
    WriteMovesEdges = 4,
}
