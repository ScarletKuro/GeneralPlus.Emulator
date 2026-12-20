// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Chips.Gpl951xx;

public sealed partial class MemoryBus
{
    /// <summary>DMA and video retain extended SPI/XIP addresses beyond the CPU window.</summary>
    public ushort ReadDevice(uint address)
    {
        address &= 0x0fffffff;
        if (address > AddressMask)
        {
            return Flash.ReadWord((address - 0x9000) * 2);
        }
        return Read(address);
    }

    /// <summary>
    /// DMA write: addresses in the CPU window behave as <see cref="Write"/>;
    /// the extended XIP aperture beyond it ignores writes.
    /// </summary>
    /// <param name="address">Device word address; the top four bits are ignored.</param>
    /// <param name="value">Word to store.</param>
    public void WriteDevice(uint address, ushort value)
    {
        address &= 0x0fffffff;
        if (address <= AddressMask)
        {
            Write(address, value);
        }
        // The extended XIP aperture is read-only, like the CPU's ROM window.
    }
}
