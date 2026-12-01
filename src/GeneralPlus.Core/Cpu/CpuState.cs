// SPDX-License-Identifier: GPL-2.0-or-later
// Adapted from MAME. Copyright Segher Boessenkool, Ryan Holtz, David Haywood.
namespace GeneralPlus.Core.Cpu;

/// <summary>Reference-width CPU state, including the Chiikawa interrupt shift contexts.</summary>
public sealed class CpuState
{
    public uint[] Registers { get; } = new uint[16];

    public uint[] SecondaryBank { get; } = new uint[4];

    public uint EnableIrq;
    public uint EnableFiq;
    public uint FirMove;
    public uint Fiq;
    public uint Irq;
    public uint PendingInterrupts;
    public uint ShiftBuffer;
    public uint IrqShiftBuffer;
    public uint FiqShiftBuffer;
    public uint Aq;
    public uint Fraction;
    public uint Bank;
    public uint NestedInterrupts;
    public uint Priority;
    public uint DivisionBit;
    public uint DivisionDividend;
    public uint DivisionDivisor;
    public uint DivisionAccumulator;
    public uint Argument0;
    public uint Argument1;
    public uint JumpDestination;
    public int CycleBudget;
    public uint PipelineWrites;
    public uint PipelineOlderWrites;
    public uint PipelineFlags;
    public uint PipelineOlderFlags;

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
        target.PipelineWrites = PipelineWrites;
        target.PipelineOlderWrites = PipelineOlderWrites;
        target.PipelineFlags = PipelineFlags;
        target.PipelineOlderFlags = PipelineOlderFlags;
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
            && PipelineWrites == other.PipelineWrites
            && PipelineOlderWrites == other.PipelineOlderWrites
            && PipelineFlags == other.PipelineFlags
            && PipelineOlderFlags == other.PipelineOlderFlags;
    }
}
