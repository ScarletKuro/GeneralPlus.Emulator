// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

public sealed partial class UnspCpu
{
    private static InstructionTimingInfo DescribeControlTiming(ushort op)
    {
        var timing = new InstructionTimingInfo { Cycles = 1 };
        int register = op & 7;
        if ((op & 0xffc0) == 0xfe00)
        {
            timing.Writes = RegisterMask(SrIndex);
        }
        else if ((op & 0xf1f8) == 0xf020 || (op & 0xf1f8) == 0xf030)
        {
            timing.Writes = RegisterMask(register);
        }
        else if ((op & 0xf1f8) == 0xf028 || (op & 0xf1f8) == 0xf038)
        {
            timing.Reads = RegisterMask(register);
            timing.Writes = (op & 0xf1f8) == 0xf028 ? RegisterMask(SrIndex) : 0;
        }
        else if ((op & 0xf3c0) == 0xf040)
        {
            timing.Cycles = 3;
            timing.Flush = true;
        }
        else if ((op & 0xf3c0) == 0xf240)
        {
            timing.Cycles = 2;
        }
        else if ((op & 0xffc0) == 0xfe80 || (op & 0xffc0) == 0xfec0)
        {
            timing.Cycles = 3;
            timing.Flush = true;
            if ((op & 0xffc0) == 0xfec0)
            {
                timing.TargetFetch = true;
                timing.TargetReads = RegisterMask(R3Index) | RegisterMask(R4Index);
                timing.Reads = timing.TargetReads;
            }
        }
        else if ((op & 0xf1f8) is 0xf008 or 0xf108)
        {
            timing.Multiply = true;
            timing.Reads = RegisterMask((op >> 9) & 7) | RegisterMask(register);
            timing.Writes = RegisterMask(R3Index) | RegisterMask(R4Index);
        }
        else if ((op & 0xf1c0) == 0xf140)
        {
            if ((op & 0xf1e7) == 0xf161)
            {
                timing.Cycles = 4;
                timing.Flush = true;
                timing.TargetFetch = true;
                timing.TargetReads = RegisterMask(R3Index) | RegisterMask(R4Index);
                timing.Reads = timing.TargetReads;
            }
            else if ((op & 0xf1e7) == 0xf163)
            {
                timing.Reads = RegisterMask(R2Index) | RegisterMask(R3Index) | RegisterMask(R4Index);
                timing.Writes = RegisterMask(R3Index);
            }
            else if ((op & 0xf1e7) == 0xf164)
            {
                timing.Reads = RegisterMask(R4Index);
                timing.Writes = RegisterMask(R2Index);
            }
        }
        // MULS ss (bit 8 set) and us (bit 8 clear); the far goto and JMPR share
        // the us pattern with register 7, the program counter.
        else if (op != 0xff80 && ((op & 0xf180) == 0xf180
            || ((op & 0xf180) == 0xf080 && (op & 0xffc0) is not (0xfe80 or 0xfec0))))
        {
            int left = (op >> 9) & 7;
            int right = op & 7;
            timing.Cycles = 0; // Dynamic FIR state and operand buses select the formula.
            timing.Reads = RegisterMask(left) | RegisterMask(right);
            timing.AddressReads = timing.Reads;
            timing.Writes = timing.Reads | RegisterMask(R3Index) | RegisterMask(R4Index);
            timing.Multiply = true;
        }
        return timing;
    }

    private int MulsCycles(ushort op)
    {
        int count = (op >> 3) & 15;
        count = count == 0 ? 16 : count;
        uint left = RegisterAt((op >> 9) & 7);
        uint right = RegisterAt(op & 7);
        bool conflict = (MemoryRegion?.Invoke(left) ?? 0) == (MemoryRegion?.Invoke(right) ?? 0);
        bool move = State.FirMove != 0;
        if (conflict)
        {
            return move ? 3 * count : (2 * count) + 2;
        }
        return move ? (2 * count) + 1 : count + 2;
    }

    private static InstructionTimingInfo DescribeBitAndShiftTiming(ushort op)
    {
        int destination = (op >> 9) & 7;
        int source = op & 7;
        var timing = new InstructionTimingInfo
        {
            Cycles = 1,
            Reads = RegisterMask(destination)
        };
        if ((op & 0xf1f8) == 0xe008)
        {
            timing.Reads |= RegisterMask(source);
            timing.Writes = RegisterMask(R3Index) | RegisterMask(R4Index);
            timing.Multiply = true;
        }
        else if ((op & 0xf188) == 0xe108)
        {
            timing.Reads |= RegisterMask(source);
            timing.ShiftReads = timing.Reads;
            int shift = (op >> 4) & 7;
            timing.Writes = (shift & 1) != 0
                ? RegisterMask(R3Index) | RegisterMask(R4Index) : RegisterMask(destination);
        }
        else
        {
            bool memory = (op & 0x100) != 0;
            if (((op & 0x80) == 0 && (op & 0x40) == 0) || (op & 0x180) == 0x100)
            {
                timing.Reads |= RegisterMask(source);
            }
            if (memory)
            {
                timing.AddressReads = RegisterMask(destination);
                if ((op & 0x40) != 0)
                {
                    timing.AddressReads |= RegisterMask(SrIndex);
                }
            }
            else if ((op & 0x30) != 0)
            {
                timing.Writes = RegisterMask(destination);
            }
        }
        return timing;
    }
}
