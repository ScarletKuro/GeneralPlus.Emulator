// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Dma;

namespace GeneralPlus.Core.Chips.Gpl951;

public sealed partial class MemoryBus
{
    /// <summary>Optional hardware-register read/write diagnostics: word address, value and write flag.</summary>
    /// <remarks>
    /// Called only for register handlers; debugger inspection through Peek never invokes it.
    /// It is separate from the internal access observer that loop fast-forward
    /// uses: both can be active at once (a replay records hardware history
    /// while loops are being recorded), and the loop path stays a single call.
    /// </remarks>
    public Action<uint, ushort, bool>? RegisterAccessed { get; set; }

    /// <summary>Optional observer of the words sprite copies read and write; set through the machine.</summary>
    internal Action<DmaAccess>? SpriteCopied { get; set; }

    /// <summary>Inspects CPU-visible memory without executing register reads or advancing machine time.</summary>
    /// <remarks>Peripheral addresses return their stored register shadows, not FIFO, ADC or RNG reads.</remarks>
    public ushort Peek(uint address)
    {
        address &= AddressMask;
        if (address is >= 0x7000 and < 0x7300 || address is >= 0x7800 and < 0x8000)
        {
            return Memory[address];
        }
        return Read(address);
    }
}
