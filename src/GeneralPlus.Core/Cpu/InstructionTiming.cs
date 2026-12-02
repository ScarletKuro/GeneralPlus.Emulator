// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Compact execution form of an <see cref="InstructionTimingInfo"/>: the
/// section 6.3 dependency rules folded into <see cref="PipelineHazards"/>
/// masks, so stall accounting is a few mask tests.
/// </summary>
internal struct InstructionTiming
{
    /// <summary>Hazards of the previous instruction that stall this one by a cycle.</summary>
    public uint PreviousStalls;

    /// <summary>Hazards of the instruction before the previous one that stall this one by a cycle.</summary>
    public uint OlderStalls;

    /// <summary>Hazards this instruction always leaves; data writes and bank changes are added as they happen.</summary>
    public uint Hazards;

    /// <summary>Base cycles; zero marks MULS, whose cost depends on state.</summary>
    public byte Cycles;

    public TimingTraits Traits;

    public static InstructionTiming From(in InstructionTimingInfo info)
    {
        const uint multiplyResults = (1u << 3) | (1u << 4);
        const uint bankedRegisters = 0x1e;
        // Multiplier results forward after two cycles: one stall when the
        // older instruction multiplied (two when the previous one did; see
        // FinishInstructionTiming). A bank change stalls readers of R1-R4
        // for two instructions, as do registers forming a jump target.
        uint olderStalls = info.TargetReads
            | ((info.Reads & multiplyResults) != 0 ? PipelineHazards.Multiply : 0)
            | ((info.Reads & bankedRegisters) != 0 ? PipelineHazards.BankChange : 0);
        // Address and shifter operands are needed one cycle early, as is the
        // carry for rotates through carry.
        uint previousStalls = olderStalls | info.AddressReads | info.ShiftReads
            | (info.ReadsCarryEarly ? PipelineHazards.CarryWrite : 0);
        uint hazards = info.Writes
            | (info.Branch ? PipelineHazards.Branch : 0)
            | (info.Multiply ? PipelineHazards.Multiply : 0)
            | (info.WritesCarry ? PipelineHazards.CarryWrite : 0);
        if ((info.Writes | info.AddressReads | info.ShiftReads | info.TargetReads) > PipelineHazards.Registers)
        {
            throw new ArgumentOutOfRangeException(nameof(info), "Register masks cover 16 registers.");
        }
        TimingTraits traits = TimingTraits.None;
        traits |= info.Flush ? TimingTraits.Flush : 0;
        traits |= info.TargetFetch ? TimingTraits.TargetFetch : 0;
        return new InstructionTiming
        {
            PreviousStalls = previousStalls,
            OlderStalls = olderStalls,
            Hazards = hazards,
            Cycles = checked((byte)info.Cycles),
            Traits = traits
        };
    }

    public readonly bool Has(TimingTraits trait)
    {
        return (Traits & trait) != 0;
    }
}
