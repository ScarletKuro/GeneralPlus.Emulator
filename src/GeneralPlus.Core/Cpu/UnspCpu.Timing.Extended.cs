// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

public sealed partial class UnspCpu
{
    private static InstructionTimingInfo DescribeExtendedTiming(ushort extension)
    {
        int group = (extension >> 4) & 31;
        int operation = extension >> 12;
        int destination = ((extension >> 9) & 7) | ((extension >> 5) & 8);
        int source = extension & 15;
        var timing = new InstructionTimingInfo
        {
            Cycles = 2,
            WritesCarry = operation is <= 4 or 6
        };
        if (group == 2)
        {
            int count = (extension >> 12) & 7;
            count = count == 0 ? 8 : count;
            bool push = (extension & 0x8000) != 0;
            timing.Cycles = count + (push ? 2 : 3);
            timing.Reads = RegisterMask(source);
            timing.Writes = timing.Reads;
            timing.AddressReads = timing.Reads;
            int index = (extension >> 9) & 7;
            for (int item = 0; item < count; item++)
            {
                if (push)
                {
                    timing.Reads |= RegisterMask(((index - item) & 7) + 8);
                }
                else
                {
                    timing.Writes |= RegisterMask(((index + item + 1) & 7) + 8);
                }
            }
            return timing;
        }

        if (group is 0 or 16)
        {
            timing.Reads = RegisterMask(source);
        }
        else if (group is 4 or 20)
        {
            timing.Cycles = 3;
            timing.Reads = operation == 9 ? 0 : RegisterMask(source);
        }
        else if (group is 6 or 22 or 7 or 23)
        {
            timing.Cycles = 3;
            timing.Reads = operation == 9 ? 0 : RegisterMask(source);
        }
        else
        {
            destination = ((extension >> 9) & 7) + 8;
            if (group is >= 8 and <= 11)
            {
                int pointer = (extension & 7) + 8;
                timing.Cycles = (extension & 0x18) == 0x18 ? 4 : 3;
                timing.AddressReads = RegisterMask(pointer);
                if ((extension & 0x20) != 0)
                {
                    timing.AddressReads |= RegisterMask(SrIndex);
                }
                if ((extension & 0x18) != 0)
                {
                    timing.Writes |= RegisterMask(pointer);
                }
            }
            else if (group is >= 12 and <= 15)
            {
                timing.Cycles = operation == 13 ? 2 : 3;
                timing.AddressReads = RegisterMask(BpIndex);
            }
        }
        timing.Reads |= timing.AddressReads;
        if (operation != 9 && group is not (4 or 20 or 6 or 22))
        {
            timing.Reads |= RegisterMask(destination);
        }
        if (operation is not (4 or 12 or 13) && group is not (7 or 23))
        {
            timing.Writes |= RegisterMask(destination);
        }
        if ((timing.Writes & RegisterMask(PcIndex)) != 0)
        {
            timing.Cycles += 2;
            timing.Flush = true;
        }
        return timing;
    }
}
