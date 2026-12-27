// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Dma;

namespace GeneralPlus.Core.Chips.Gpl951;

public sealed partial class Gpl951xx
{
    /// <summary>Optional observer of the words DMA and sprite copies read and write; it must not change the machine.</summary>
    public Action<DmaAccess>? DmaAccessed
    {
        get => _dma.Accessed;
        set
        {
            _dma.Accessed = value;
            Bus.SpriteCopied = value;
        }
    }

    /// <summary>The input levels a processor reset returns to, one word per GPIO port.</summary>
    public ReadOnlySpan<ushort> InputDefaults => _inputDefaults;

    /// <summary>The CPU address of a word DMA addresses, or null beyond the CPU's address space.</summary>
    public static uint? CpuAddress(uint dmaAddress)
    {
        dmaAddress &= 0x0fffffff;
        return dmaAddress <= MemoryBus.AddressMask ? dmaAddress : null;
    }
}
