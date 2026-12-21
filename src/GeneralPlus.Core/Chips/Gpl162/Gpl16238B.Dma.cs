// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;

namespace GeneralPlus.Core.Chips.Gpl162;

public sealed partial class Gpl16238B
{
    private bool _transferring;

    /// <summary>Completed synchronous DMA transfers across all four channels.</summary>
    public long DmaTransfers { get; private set; }

    private void Transfer(uint channel, ushort mode)
    {
        if (_transferring)
        {
            throw new NotSupportedException("Nested DMA transfers are not supported.");
        }
        uint source = Pair(channel + 1) & UnspCpu.ProgramCounterMask;
        uint destination = Pair(channel + 2) & UnspCpu.ProgramCounterMask;
        // The upper nibble of the count carries flags even on short fills.
        uint count = Pair(channel + 3) & 0x0fff_ffff;
        bool pack = (mode & 0x1000) != 0;
        bool split = (mode & 0x2000) != 0;
        if (count > _memory.Length || (pack && (count & 1) != 0))
        {
            throw new NotSupportedException($"Unsupported DMA length {count} for mode {mode:x4}.");
        }
        int sourceStep = (mode & 0xa0) switch { 0 => 1, 0x20 => -1, _ => 0 };
        int destinationStep = (mode & 0x50) switch { 0 => 1, 0x10 => -1, _ => 0 };
        _transferring = true;
        try
        {
            while (count > 0)
            {
                ushort word = Read(source);
                count--;
                if (pack)
                {
                    // Two byte reads from the same peripheral FIFO, low byte first.
                    word = (ushort)((word & 255) | Read(source) << 8);
                    count--;
                }
                source = Advance(source, sourceStep);
                if (split)
                {
                    Write(destination, (byte)word);
                    destination = Advance(destination, destinationStep);
                    word >>= 8;
                }
                Write(destination, word);
                destination = Advance(destination, destinationStep);
            }
        }
        finally
        {
            _transferring = false;
        }
        _memory[channel] &= 0xfffe;
        _memory[channel + 3] = 0;
        _memory[channel + 6] = 0;
        _memory[0x7abf] |= (ushort)(1 << (int)((channel - 0x7a80) / 8));
        DmaTransfers++;
    }

    private uint Pair(uint low) => _memory[low] | (uint)_memory[low + 3] << 16;

    private static uint Advance(uint address, int step) => (uint)(address + step) & UnspCpu.ProgramCounterMask;
}
