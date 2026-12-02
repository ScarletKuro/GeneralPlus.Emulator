// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>
/// What an instruction leaves in the pipeline for the next two instructions,
/// as one word: the registers it wrote in bits 0-15 and the effects below in
/// bits 16-20. An instruction stalls when its dependency mask intersects the
/// hazards of the previous (or, for some dependencies, the one before)
/// instruction, so dependency checks are mask tests.
/// </summary>
internal static class PipelineHazards
{
    /// <summary>Registers written; the bit index is the register number.</summary>
    public const uint Registers = 0xffff;

    /// <summary>Shift of the effect bits; checkpoints store registers and effects separately.</summary>
    public const int EffectShift = 16;

    /// <summary>Highest valid hazard word.</summary>
    public const uint All = (1u << (EffectShift + 5)) - 1;

    /// <summary>Wrote data memory.</summary>
    public const uint DataWrite = 1u << EffectShift;

    /// <summary>Conditional branch (not taken: taken branches flush).</summary>
    public const uint Branch = 2u << EffectShift;

    /// <summary>Produced multiplier results in R3/R4.</summary>
    public const uint Multiply = 4u << EffectShift;

    /// <summary>Changed the register bank.</summary>
    public const uint BankChange = 8u << EffectShift;

    /// <summary>Wrote the carry flag.</summary>
    public const uint CarryWrite = 16u << EffectShift;
}
