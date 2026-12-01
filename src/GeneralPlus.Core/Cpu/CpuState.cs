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
}
