// SPDX-License-Identifier: GPL-2.0-or-later
// Stepping on each read from MAME spg2xx_io.cpp, BSD-3-Clause, copyright Ryan Holtz.
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Peripherals;

/// <summary>
/// P_Random0 and P_Random1: two 15-bit shift registers with the polynomial
/// x^15 + x^14 + 1, which start from their own defaults and take any value
/// firmware writes. Each read returns the word and steps its register.
/// </summary>
/// <remarks>
/// The polynomial, the defaults and the writes are documented for the GPL32900A,
/// a later chip with the same registers, and match MAME's SPG2xx model. What
/// makes the hardware step is not documented.
/// </remarks>
internal sealed class RandomNumberGenerator(ushort[] memory)
{
    /// <summary>P_Random0; P_Random1 follows it.</summary>
    internal const uint FirstRegister = 0x70e0;
    internal const uint LastRegister = 0x70e1;

    private const ushort FirstDefault = 0x1418;
    private const ushort LastDefault = 0x1658;

    // Bit 15 is always clear: firmware uses the word as a signed number.
    private const ushort Mask = 0x7fff;

    internal static bool IsRegister(uint address) => address is >= FirstRegister and <= LastRegister;

    internal void Map(RegisterMap map)
    {
        map.MapRead(FirstRegister, LastRegister, Next);
        map.MapWrite(FirstRegister, LastRegister, (address, _, value) => memory[address] = (ushort)(value & Mask));
    }

    internal void Reset()
    {
        memory[FirstRegister] = FirstDefault;
        memory[LastRegister] = LastDefault;
    }

    /// <param name="archive">The checkpoint being written or read, whose memory is already in place.</param>
    /// <param name="stored">
    /// Whether the checkpoint holds the two words. Older ones hold the 32-bit state of
    /// another generator, which starts these, but never at zero, where they would stay.
    /// </param>
    internal void Archive(SessionArchive archive, bool stored)
    {
        uint state = archive.U32((uint)((memory[LastRegister] << 16) | memory[FirstRegister]));
        if (!archive.Reading)
        {
            return;
        }
        memory[FirstRegister] = (ushort)(state & Mask);
        memory[LastRegister] = (ushort)((state >> 16) & Mask);
        if (!stored && memory[FirstRegister] == 0)
        {
            memory[FirstRegister] = FirstDefault;
        }
        if (!stored && memory[LastRegister] == 0)
        {
            memory[LastRegister] = LastDefault;
        }
    }

    private ushort Next(uint address)
    {
        ushort value = memory[address];
        int feedback = ((value >> 14) ^ (value >> 13)) & 1;
        memory[address] = (ushort)(((value << 1) | feedback) & Mask);
        return value;
    }
}
