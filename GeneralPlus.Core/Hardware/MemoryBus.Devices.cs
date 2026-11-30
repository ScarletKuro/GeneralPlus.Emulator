// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Hardware;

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
