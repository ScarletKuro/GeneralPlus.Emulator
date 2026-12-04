// SPDX-License-Identifier: GPL-2.0-or-later
// Adapted from MAME. Copyright Segher Boessenkool, Ryan Holtz, David Haywood.
namespace GeneralPlus.Core.Cpu;

/// <summary>Reference-width CPU state, including the interrupt shift contexts.</summary>
public sealed class CpuState
{
    /// <summary>
    /// Register file: 0 SP, 1-4 R1-R4, 5 BP, 6 SR (data segment, flags and
    /// code segment), 7 PC, and 8-15 the extended registers R8-R15 used by
    /// extended instructions.
    /// </summary>
    public uint[] Registers { get; } = new uint[16];

    /// <summary>The inactive bank of R1-R4, swapped with the live registers when the FR bank bit changes.</summary>
    public uint[] SecondaryBank { get; } = new uint[4];

    /// <summary>FR bit 5: IRQ enable.</summary>
    public uint EnableIrq;
    /// <summary>FR bit 6: FIQ enable.</summary>
    public uint EnableFiq;
    /// <summary>FR bit 11: whether multiply-accumulate (MULS) shifts its FIR data buffer in memory; set by FIR_MOV ON.</summary>
    public uint FirMove;
    /// <summary>Non-zero while an FIQ handler is running (from FIQ entry until RETI).</summary>
    public uint Fiq;
    /// <summary>Non-zero while an IRQ handler is running (from IRQ entry until RETI).</summary>
    public uint Irq;
    /// <summary>Asserted interrupt input lines: bit 0 FIQ, bits 1-8 IRQ0-IRQ7.</summary>
    public uint PendingInterrupts;
    /// <summary>4-bit shift buffer (FR bits 10-7) for bits shifted out by shift operations, used outside interrupt handlers.</summary>
    public uint ShiftBuffer;
    /// <summary>Shift buffer used while a non-nested IRQ handler runs.</summary>
    public uint IrqShiftBuffer;
    /// <summary>Shift buffer used while the FIQ handler runs.</summary>
    public uint FiqShiftBuffer;
    /// <summary>FR bit 14: the AQ flag, the sign of the DIVQ partial remainder.</summary>
    public uint Aq;
    /// <summary>FR bit 12: fraction mode set by FRACTION ON/OFF.</summary>
    /// <remarks>Stored and reported through FR only; like the reference, multiplication does not apply it.</remarks>
    public uint Fraction;
    /// <summary>FR bit 13: selects which bank of R1-R4 is live (see <see cref="SecondaryBank"/>).</summary>
    public uint Bank;
    /// <summary>FR bit 4: IRQ nesting enable (INE); a nested IRQ may preempt a lower-priority handler.</summary>
    public uint NestedInterrupts;
    /// <summary>FR bits 3-0: IRQ priority level; IRQn is accepted only when n is below it, and nested IRQ entry lowers it to n.</summary>
    public uint Priority;
    /// <summary>Remaining DIVQ steps of the current division, counting down from 15; <see cref="uint.MaxValue"/> means no division is in progress.</summary>
    public uint DivisionBit;
    /// <summary>DIVQ dividend latched from R4:R3 at the first step, shifted left as quotient bits enter.</summary>
    public uint DivisionDividend;
    /// <summary>DIVQ divisor latched from R2 at the first step.</summary>
    public uint DivisionDivisor;
    /// <summary>DIVQ partial remainder.</summary>
    public uint DivisionAccumulator;
    /// <summary>Recompiler scratch argument carried over from the reference CPU state (MAME <c>m_arg0</c>).</summary>
    /// <remarks>Unused by the interpreter; kept so native checkpoints round-trip.</remarks>
    public uint Argument0;
    /// <summary>Recompiler scratch argument carried over from the reference CPU state (MAME <c>m_arg1</c>).</summary>
    /// <remarks>Unused by the interpreter; kept so native checkpoints round-trip.</remarks>
    public uint Argument1;
    /// <summary>Recompiler jump target carried over from the reference CPU state (MAME <c>m_jmpdest</c>).</summary>
    /// <remarks>Unused by the interpreter; kept so native checkpoints round-trip.</remarks>
    public uint JumpDestination;
    /// <summary>Negative CPU-cycle cost of the last instruction, including any interrupt entry that followed it.</summary>
    /// <remarks>Kept for checkpoint compatibility; machine timing uses the scheduler's pending cycles instead.</remarks>
    public int CycleBudget;
    /// <summary>Pipeline hazards of the previous instruction (see PipelineHazards).</summary>
    public uint PipelineHazards;
    /// <summary>Pipeline hazards of the instruction before the previous one.</summary>
    public uint PipelineOlderHazards;

    internal void CopyTo(CpuState target)
    {
        Registers.CopyTo(target.Registers, 0);
        SecondaryBank.CopyTo(target.SecondaryBank, 0);
        target.EnableIrq = EnableIrq;
        target.EnableFiq = EnableFiq;
        target.FirMove = FirMove;
        target.Fiq = Fiq;
        target.Irq = Irq;
        target.PendingInterrupts = PendingInterrupts;
        target.ShiftBuffer = ShiftBuffer;
        target.IrqShiftBuffer = IrqShiftBuffer;
        target.FiqShiftBuffer = FiqShiftBuffer;
        target.Aq = Aq;
        target.Fraction = Fraction;
        target.Bank = Bank;
        target.NestedInterrupts = NestedInterrupts;
        target.Priority = Priority;
        target.DivisionBit = DivisionBit;
        target.DivisionDividend = DivisionDividend;
        target.DivisionDivisor = DivisionDivisor;
        target.DivisionAccumulator = DivisionAccumulator;
        target.Argument0 = Argument0;
        target.Argument1 = Argument1;
        target.JumpDestination = JumpDestination;
        target.CycleBudget = CycleBudget;
        target.PipelineHazards = PipelineHazards;
        target.PipelineOlderHazards = PipelineOlderHazards;
    }

    internal bool Matches(CpuState other)
    {
        return Registers.AsSpan().SequenceEqual(other.Registers)
            && SecondaryBank.AsSpan().SequenceEqual(other.SecondaryBank)
            && EnableIrq == other.EnableIrq
            && EnableFiq == other.EnableFiq
            && FirMove == other.FirMove
            && Fiq == other.Fiq
            && Irq == other.Irq
            && PendingInterrupts == other.PendingInterrupts
            && ShiftBuffer == other.ShiftBuffer
            && IrqShiftBuffer == other.IrqShiftBuffer
            && FiqShiftBuffer == other.FiqShiftBuffer
            && Aq == other.Aq
            && Fraction == other.Fraction
            && Bank == other.Bank
            && NestedInterrupts == other.NestedInterrupts
            && Priority == other.Priority
            && DivisionBit == other.DivisionBit
            && DivisionDividend == other.DivisionDividend
            && DivisionDivisor == other.DivisionDivisor
            && DivisionAccumulator == other.DivisionAccumulator
            && Argument0 == other.Argument0
            && Argument1 == other.Argument1
            && JumpDestination == other.JumpDestination
            && CycleBudget == other.CycleBudget
            && PipelineHazards == other.PipelineHazards
            && PipelineOlderHazards == other.PipelineOlderHazards;
    }
}
