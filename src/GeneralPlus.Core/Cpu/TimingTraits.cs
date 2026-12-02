// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>Opcode-static timing properties that are not pipeline hazards.</summary>
[Flags]
internal enum TimingTraits : byte
{
    None = 0,
    /// <summary>Always flushes the pipeline.</summary>
    Flush = 1,
    /// <summary>Fetches from a computed target address.</summary>
    TargetFetch = 2,
}
