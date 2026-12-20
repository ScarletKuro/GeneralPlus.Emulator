// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl951xx;

namespace GeneralPlus.Core.Tests;

internal static class SyntheticMachine
{
    public static Gpl951xx Create(bool overshoot = false)
    {
        var boot = new byte[MemoryBus.BootRomSize];
        ushort[] program = overshoot ? [0x9309, 1, 0xee43] : [0xee41];
        for (int index = 0; index < program.Length; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(index * 2), program[index]);
        }
        BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(boot.Length - 2), 0x8000);
        var machine = new Gpl951xx(boot);
        machine.Bus.Write(0x7807, 0x8009); // 96 MHz PLL / 2 = 48 MHz.
        return machine;
    }
}
