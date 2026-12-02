// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Compact execution form of an <see cref="InstructionTimingInfo"/>, holding
/// exactly what dependency-stall accounting needs with its masks combined.
/// </summary>
internal struct InstructionTiming
{
    /// <summary>Registers written, as seen by the following instructions.</summary>
    public ushort Writes;
    /// <summary>Address and shifter operands, needed one cycle early.</summary>
    public ushort EarlyReads;
    /// <summary>Registers forming a computed jump or call target.</summary>
    public ushort TargetReads;
    /// <summary>Base cycles; zero marks MULS, whose cost depends on state.</summary>
    public byte Cycles;
    public TimingTraits Traits;

    public static InstructionTiming From(in InstructionTimingInfo info)
    {
        const uint multiplyResults = 1u << 3 | 1u << 4;
        const uint bankedRegisters = 0x1e;
        TimingTraits traits = TimingTraits.None;
        traits |= info.ReadsCarryEarly ? TimingTraits.ReadsCarryEarly : 0;
        traits |= (info.Reads & multiplyResults) != 0 ? TimingTraits.ReadsMultiplyResults : 0;
        traits |= (info.Reads & bankedRegisters) != 0 ? TimingTraits.ReadsBankedRegisters : 0;
        traits |= info.Branch ? TimingTraits.Branch : 0;
        traits |= info.Flush ? TimingTraits.Flush : 0;
        traits |= info.TargetFetch ? TimingTraits.TargetFetch : 0;
        traits |= info.Multiply ? TimingTraits.Multiply : 0;
        traits |= info.WritesCarry ? TimingTraits.WritesCarry : 0;
        return new InstructionTiming
        {
            Writes = checked((ushort)info.Writes),
            EarlyReads = checked((ushort)(info.AddressReads | info.ShiftReads)),
            TargetReads = checked((ushort)info.TargetReads),
            Cycles = checked((byte)info.Cycles),
            Traits = traits
        };
    }

    public readonly bool Has(TimingTraits trait)
    {
        return (Traits & trait) != 0;
    }
}
