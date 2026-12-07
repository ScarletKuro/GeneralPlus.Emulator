// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.CompilerServices;

namespace GeneralPlus.Core.Cpu;

/// <summary>
/// The register file: 0 SP, 1-4 R1-R4, 5 BP, 6 SR (data segment, flags and
/// code segment), 7 PC, and 8-15 the extended registers R8-R15 used by
/// extended instructions.
/// </summary>
/// <remarks>
/// Stored inline in <see cref="CpuState"/>, which the CPU holds inline, so
/// the hot execution paths address registers from the CPU object itself
/// rather than through a separate array.
/// </remarks>
[InlineArray(Length)]
public struct CpuRegisters
{
    /// <summary>Number of registers.</summary>
    public const int Length = 16;

    private uint _element;
}
