// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/machine.cpp. GPL951xx reference copyright David Haywood.
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Chips.Gpl951xx;

public sealed partial class Gpl951xx
{
    private void Dma(int channel)
    {
        int address = 0x7a80 + channel * 8;
        ushort mode = _memory[address];
        uint source = _memory[address + 1] | ((uint)_memory[address + 4] << 16);
        uint destination = _memory[address + 2] | ((uint)_memory[address + 5] << 16);
        uint length = (_memory[address + 3] | ((uint)_memory[address + 6] << 16)) & 0x0fffffff;
        if (length > 0x800000)
        {
            throw new InvalidOperationException("DMA length exceeds address space.");
        }

        int sourceDelta = (mode & 0x80) != 0 ? 0 : (mode & 0x20) != 0 ? -1 : 1;
        int destinationDelta = (mode & 0x40) != 0 ? 0 : (mode & 0x10) != 0 ? -1 : 1;
        for (uint i = 0; i < length; i++)
        {
            ushort value = Bus.ReadDevice(source);
            if ((mode & 0x1000) != 0)
            {
                // Both reads intentionally use the same address, including FIFO side effects.
                value = (ushort)((value & 255) | (Bus.ReadDevice(source) << 8));
                i++;
            }

            source = unchecked(source + (uint)sourceDelta);
            if ((mode & 0x2000) != 0)
            {
                Bus.WriteDevice(destination, (ushort)(value & 255));
                destination = unchecked(destination + (uint)destinationDelta);
                Bus.WriteDevice(destination, (ushort)(value >> 8));
            }
            else
            {
                Bus.WriteDevice(destination, value);
            }

            destination = unchecked(destination + (uint)destinationDelta);
        }

        _memory[address] &= 0xf7;
        for (int i = 1; i < 7; i++)
        {
            _memory[address + i] = 0;
        }

        _memory[0x7abf] |= (ushort)(1 << channel);
        _dmaLatched[channel] = false;
    }

    /// <summary>
    /// Two DMA channels of eight registers from 0x7a80. Writing the length
    /// latches a transfer, which starts once the channel is enabled.
    /// </summary>
    private void MapDmaRegisters(RegisterMap map)
    {
        map.MapWrite(0x7a80, 0x7a8f, WriteDmaRegister);
    }

    private void WriteDmaRegister(uint address, ushort old, ushort value)
    {
        int channel = (int)((address - 0x7a80) / 8);
        int register = (int)((address - 0x7a80) % 8);
        if (register == 3)
        {
            _dmaLatched[channel] = true;
        }
        if ((register == 0 || register == 3) && (_memory[0x7a80 + channel * 8] & 1) != 0
            && _dmaLatched[channel])
        {
            Dma(channel);
        }
    }
}
