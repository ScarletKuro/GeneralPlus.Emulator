// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.CompilerServices;

namespace GeneralPlus.Core.Cpu;

/// <summary>The inactive bank of R1-R4, swapped with the live registers when the FR bank bit changes.</summary>
[InlineArray(Length)]
public struct CpuRegisterBank
{
    /// <summary>Number of banked registers.</summary>
    public const int Length = 4;

    private uint _element;
}
