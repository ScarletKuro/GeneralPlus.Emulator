// SPDX-License-Identifier: GPL-2.0-or-later
// Register behavior derived from MAME generalplus_gpl_dma.cpp, BSD-3-Clause, copyright David Haywood.
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Peripherals.Dma;

/// <summary>
/// The system DMA controller GPL951xx (two channels) and GPL162xx (four)
/// share: eight registers per channel from 0x7a80 and the completion flags at
/// 0x7abf. Transfers complete at once.
/// </summary>
/// <param name="registers">The machine's register words, indexed by word address.</param>
/// <param name="channels">Channels the chip has.</param>
/// <param name="read">Reads a word as the DMA does, including FIFO side effects.</param>
/// <param name="write">Writes a word as the DMA does.</param>
internal sealed class DmaController(ushort[] registers, int channels, Func<uint, ushort> read, Action<uint, ushort> write)
{
    private const uint First = 0x7a80;
    private const uint Status = 0x7abf;
    private const uint MaximumLength = 0x800000;
    private bool _transferring;

    /// <summary>Per channel, whether a length was written since its last transfer: checkpoint state.</summary>
    public bool[] Latched { get; } = new bool[channels];

    /// <summary>Called after each transfer with the channel and the control word that started it.</summary>
    public Action<int, ushort>? Completed { get; set; }

    /// <summary>Attach the channel registers and the write-one-to-clear completion flags.</summary>
    public void MapRegisters(RegisterMap map)
    {
        map.MapWrite(First, First + (uint)channels * 8 - 1, WriteChannelRegister);
        map.MapWrite(Status, (address, old, value) => registers[address] = (ushort)(old & ~value));
    }

    /// <summary>Forget written lengths; the machine clears the register words.</summary>
    public void Reset()
    {
        Array.Clear(Latched);
    }

    /// <summary>Writing the length latches a transfer, which starts once the channel is enabled.</summary>
    private void WriteChannelRegister(uint address, ushort old, ushort value)
    {
        int channel = (int)((address - First) / 8);
        int register = (int)((address - First) % 8);
        if (register == 3)
        {
            Latched[channel] = true;
        }
        if (register is 0 or 3 && (registers[First + channel * 8] & 1) != 0 && Latched[channel])
        {
            Transfer(channel);
        }
    }

    private void Transfer(int channel)
    {
        if (_transferring)
        {
            throw new NotSupportedException("A DMA transfer that starts another is not supported.");
        }
        uint control = First + (uint)channel * 8;
        ushort mode = registers[control];
        uint source = Pair(control + 1);
        uint destination = Pair(control + 2);
        // The upper nibble of the length carries flags.
        uint length = Pair(control + 3) & 0x0fffffff;
        if (length > MaximumLength)
        {
            throw new InvalidOperationException("DMA length exceeds address space.");
        }

        _transferring = true;
        try
        {
            Copy(mode, source, destination, length);
        }
        finally
        {
            _transferring = false;
        }

        registers[control] &= 0xf7;
        Array.Clear(registers, (int)control + 1, 6);
        registers[Status] |= (ushort)(1 << channel);
        Latched[channel] = false;
        Completed?.Invoke(channel, mode);
    }

    private void Copy(ushort mode, uint source, uint destination, uint length)
    {
        int sourceStep = (mode & 0x80) != 0 ? 0 : (mode & 0x20) != 0 ? -1 : 1;
        int destinationStep = (mode & 0x40) != 0 ? 0 : (mode & 0x10) != 0 ? -1 : 1;
        bool byteSource = (mode & 0x1000) != 0;
        bool byteDestination = (mode & 0x2000) != 0;
        for (uint i = 0; i < length; i++)
        {
            ushort value = read(source);
            if (byteSource)
            {
                // Both reads intentionally use the same address, including FIFO side effects.
                value = (ushort)((value & 255) | (read(source) << 8));
                i++;
            }

            source = unchecked(source + (uint)sourceStep);
            if (byteDestination)
            {
                write(destination, (ushort)(value & 255));
                destination = unchecked(destination + (uint)destinationStep);
                write(destination, (ushort)(value >> 8));
            }
            else
            {
                write(destination, value);
            }

            destination = unchecked(destination + (uint)destinationStep);
        }
    }

    private uint Pair(uint low)
    {
        return registers[low] | ((uint)registers[low + 3] << 16);
    }
}
