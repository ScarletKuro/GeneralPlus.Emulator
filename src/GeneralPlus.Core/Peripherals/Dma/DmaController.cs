// SPDX-License-Identifier: GPL-2.0-or-later
// Register behavior derived from MAME generalplus_gpl_dma.cpp, BSD-3-Clause, copyright David Haywood.
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Peripherals.Dma;

/// <summary>
/// The system DMA controller GPL951xx (two channels) and GPL162xx (four)
/// share: eight registers per channel from 0x7a80 and the completion flags at
/// 0x7abf. Transfers complete at once, except those a device paces.
/// </summary>
/// <param name="registers">The machine's register words, indexed by word address.</param>
/// <param name="channels">Channels the chip has.</param>
/// <param name="read">Reads a word as the DMA does, including FIFO side effects.</param>
/// <param name="write">Writes a word as the DMA does.</param>
internal sealed partial class DmaController(ushort[] registers, int channels, Func<uint, ushort> read, Action<uint, ushort> write)
{
    private const uint First = 0x7a80;
    private const uint Status = 0x7abf;
    private const ushort InterruptEnableBit = 0x0100;
    private const uint MaximumLength = 0x800000;
    private bool _transferring;

    /// <summary>Per channel, whether a length was written since its last transfer: checkpoint state.</summary>
    public bool[] Latched { get; } = new bool[channels];

    /// <summary>
    /// Channels, one per bit, whose control register was last written with the interrupt enabled.
    /// It masks the status flags at any time, so firmware ends a stream by clearing it. Kept apart
    /// from the register, whose upper half a finished software transfer clears.
    /// </summary>
    public int InterruptMask { get; private set; }

    /// <summary>Called after each transfer with the channel and the control word that started it.</summary>
    public Action<int, ushort>? Completed { get; set; }

    /// <summary>Optional observer of each word read and written.</summary>
    public Action<DmaAccess>? Accessed { get; set; }

    /// <summary>
    /// Copies a block in one step where the chip can do so with the same outcome; false leaves it to be
    /// copied word by word.
    /// </summary>
    public Func<ushort, DmaBlock, bool>? CopyWhole { get; init; }

    /// <summary>Attach the channel registers and the write-one-to-clear completion flags.</summary>
    public void MapRegisters(RegisterMap map)
    {
        map.MapWrite(First, First + ((uint)channels * 8) - 1, WriteChannelRegister);
        map.MapWrite(Status, (address, old, value) => registers[address] = (ushort)(old & ~value));
    }

    /// <summary>Forget written lengths; the machine clears the register words.</summary>
    public void Reset()
    {
        Array.Clear(Latched);
        Array.Clear(_blockCounts);
        InterruptMask = 0;
    }

    /// <summary>Saves or restores the mask, after the registers.</summary>
    public void ArchiveInterruptMask(SessionArchive archive)
    {
        InterruptMask = archive.I32(InterruptMask);
        if (!archive.Reading)
        {
            return;
        }
        // Released saves add a channel only once its transfer finished.
        for (int channel = 0; channel < Latched.Length; channel++)
        {
            if ((registers[ControlRegister(channel)] & InterruptEnableBit) != 0)
            {
                InterruptMask |= 1 << channel;
            }
        }
    }

    /// <summary>Writing the length latches a transfer, which starts once the channel is enabled.</summary>
    private void WriteChannelRegister(uint address, ushort old, ushort value)
    {
        int channel = (int)((address - First) / 8);
        int register = (int)((address - First) % 8);
        if (register == 0)
        {
            int bit = 1 << channel;
            InterruptMask = (value & InterruptEnableBit) != 0 ? InterruptMask | bit : InterruptMask & ~bit;
        }
        if (PacedDestination is not null)
        {
            TrackBlocks(channel, register, old, value);
        }
        if (register == 3)
        {
            Latched[channel] = true;
        }
        if (IsPaced(channel))
        {
            return;
        }
        if (register is 0 or 3 && (registers[ControlRegister(channel)] & EnableBit) != 0 && Latched[channel])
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
        if (_blockCounts[channel] != 0)
        {
            SetBlockCount(channel, 0);
        }
        uint control = ControlRegister(channel);
        ushort mode = registers[control];
        (uint source, uint destination, uint length) = ProgrammedBlock(channel);
        if (length > MaximumLength)
        {
            throw new InvalidOperationException("DMA length exceeds address space.");
        }

        _transferring = true;
        try
        {
            if (CopyWhole?.Invoke(mode, new DmaBlock(source, destination, length)) != true)
            {
                Copy(channel, mode, source, destination, length);
            }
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

    /// <summary>The length counts writes when the destination requests the data, otherwise reads.</summary>
    internal static bool CountsWrites(ushort mode) => (mode & WriteRequest) != 0 && (mode & ExternalMode) != 0;

    private void Copy(int channel, ushort mode, uint source, uint destination, uint length)
    {
        int sourceStep = SourceStep(mode);
        int destinationStep = (mode & 0x40) != 0 ? 0 : (mode & 0x10) != 0 ? -1 : 1;
        bool byteSource = (mode & 0x1000) != 0;
        bool byteDestination = (mode & 0x2000) != 0;
        bool countsWrites = CountsWrites(mode);
        Action<DmaAccess>? accessed = Accessed;
        for (uint i = 0; i < length; i++)
        {
            uint from = source;
            ushort value = read(source);
            accessed?.Invoke(new DmaAccess(channel, from, value, Write: false, destination));
            if (byteSource)
            {
                // Both reads intentionally use the same address, including FIFO side effects.
                ushort high = read(source);
                accessed?.Invoke(new DmaAccess(channel, from, high, Write: false, destination));
                value = (ushort)((value & 255) | (high << 8));
                if (!countsWrites)
                {
                    i++;
                }
            }

            source = unchecked(source + (uint)sourceStep);
            if (byteDestination)
            {
                write(destination, (ushort)(value & 255));
                accessed?.Invoke(new DmaAccess(channel, destination, (ushort)(value & 255), Write: true, from));
                destination = unchecked(destination + (uint)destinationStep);
                if (countsWrites && ++i == length)
                {
                    break;
                }
                write(destination, (ushort)(value >> 8));
                accessed?.Invoke(new DmaAccess(channel, destination, (ushort)(value >> 8), Write: true, from));
            }
            else
            {
                write(destination, value);
                accessed?.Invoke(new DmaAccess(channel, destination, value, Write: true, from));
            }

            destination = unchecked(destination + (uint)destinationStep);
        }
    }

    private static uint ControlRegister(int channel) => First + ((uint)channel * 8);

    private static int SourceStep(ushort mode)
    {
        return (mode & 0x80) != 0 ? 0 : (mode & 0x20) != 0 ? -1 : 1;
    }

    private DmaBlock ProgrammedBlock(int channel)
    {
        uint control = ControlRegister(channel);
        // The upper nibble of the length carries flags.
        return new DmaBlock(Pair(control + 1), Pair(control + 2), Pair(control + 3) & 0x0fffffff);
    }

    private uint Pair(uint low)
    {
        return registers[low] | ((uint)registers[low + 3] << 16);
    }
}
