// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

internal struct InstructionTimingInfo
{
    public int Cycles;
    public uint Reads;
    public uint Writes;
    public uint AddressReads;
    public uint ShiftReads;
    public uint TargetReads;
    public bool WritesCarry;
    public bool ReadsCarryEarly;
    public bool Multiply;
    public bool Branch;
    public bool Flush;
    public bool TargetFetch;
}
