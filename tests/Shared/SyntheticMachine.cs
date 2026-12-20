// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;

namespace GeneralPlus.Testing;

/// <summary>A machine running a tiny boot program, for tests that drive hardware directly.</summary>
internal static class SyntheticMachine
{
    /// <summary>
    /// A machine idling in a loop, with an optional IRQ handler that acknowledges timer A;
    /// with <paramref name="overshoot"/>, its loop is a two-word instruction that
    /// can end past a frame boundary.
    /// </summary>
    internal static Gpl951xx Create(bool overshoot = false, bool timerInterrupt = false)
    {
        var boot = new byte[MemoryBus.BootRomSize];
        ushort[] program = overshoot ? [0x9309, 1, 0xee43] : [0xee41];
        WriteBoot(boot, 0x8000, program);
        if (timerInterrupt)
        {
            WriteBoot(boot, 0x8100, [0x9309, 0xe060, 0xd311, 0x7a00, 0x9a98]);
        }
        WriteBoot(boot, 0x8fff, [0x8000]);
        var machine = new Gpl951xx(boot);
        machine.Bus.Write(0x7807, 0x8009); // 96 MHz PLL / 2 = 48 MHz.
        return machine;
    }

    private static void WriteBoot(byte[] boot, int address, ushort[] words)
    {
        for (int i = 0; i < words.Length; i++)
        {
            int offset = (address - 0x8000 + i) * 2;
            boot[offset] = (byte)words[i];
            boot[offset + 1] = (byte)(words[i] >> 8);
        }
    }
}
