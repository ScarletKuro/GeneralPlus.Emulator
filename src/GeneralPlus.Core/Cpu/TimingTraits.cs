// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>Opcode-static timing properties, precomputed from an <see cref="InstructionTimingInfo"/>.</summary>
[Flags]
internal enum TimingTraits : byte
{
    None = 0,
    /// <summary>Reads the carry flag early (rotate through carry).</summary>
    ReadsCarryEarly = 1,
    /// <summary>Reads R3 or R4, the multiplier results.</summary>
    ReadsMultiplyResults = 2,
    /// <summary>Reads R1-R4, which a bank change swaps.</summary>
    ReadsBankedRegisters = 4,
    /// <summary>Conditional branch: taken branches cost extra cycles and flush.</summary>
    Branch = 8,
    /// <summary>Always flushes the pipeline.</summary>
    Flush = 16,
    /// <summary>Fetches from a computed target address.</summary>
    TargetFetch = 32,
    /// <summary>Produces multiplier results.</summary>
    Multiply = 64,
    /// <summary>Writes the carry flag.</summary>
    WritesCarry = 128,
}
