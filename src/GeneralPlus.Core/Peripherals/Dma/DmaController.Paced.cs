// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Peripherals.Dma;

/// <summary>
/// External-request transfers: a device takes one word at a time instead of the
/// whole block moving at once. Each channel holds two programmed blocks, so
/// software refills one while the other plays. Bit names follow the vendor
/// header of the GPL951xx, which has the same controller.
/// </summary>
internal sealed partial class DmaController
{
    private const ushort EnableBit = 0x0001;
    private const ushort ExternalMode = 0x0004;
    private const ushort DoubleBufferFull = 0x0008;
    private const ushort WriteRequest = 0x8000;
    private const int BlocksPerChannel = 2;
    private readonly DmaBlock[] _blocks = new DmaBlock[channels * BlocksPerChannel];
    private readonly int[] _blockCounts = new int[channels];

    /// <summary>Destinations whose device paces external-request transfers; null when none does.</summary>
    public Func<uint, bool>? PacedDestination { get; set; }

    /// <summary>Takes the next word an enabled external-request channel holds for a device register.</summary>
    /// <returns>False when no channel has a word for it.</returns>
    public bool TryTakeWord(uint destination, out ushort word)
    {
        int channel = PacedChannel(destination);
        if (channel < 0)
        {
            word = 0;
            return false;
        }
        ref DmaBlock block = ref _blocks[channel * BlocksPerChannel];
        word = read(block.Source);
        Accessed?.Invoke(new DmaAccess(channel, block.Source, word, Write: false, destination, Paced: true));
        Accessed?.Invoke(new DmaAccess(channel, destination, word, Write: true, block.Source, Paced: true));
        ushort mode = registers[ControlRegister(channel)];
        block = block with
        {
            Source = unchecked(block.Source + (uint)SourceStep(mode)),
            Length = block.Length - 1,
        };
        if (block.Length == 0)
        {
            FinishBlock(channel, mode);
        }
        return true;
    }

    /// <summary>Words left in the block now feeding a device register; 0 when none does.</summary>
    public uint PacedWordsLeft(uint destination)
    {
        int channel = PacedChannel(destination);
        return channel < 0 ? 0 : _blocks[channel * BlocksPerChannel].Length;
    }

    /// <summary>Written lengths and the blocks devices are still taking words from.</summary>
    internal void Archive(SessionArchive archive)
    {
        archive.Values(Latched);
        for (int channel = 0; channel < _blockCounts.Length; channel++)
        {
            int count = archive.I32(_blockCounts[channel]);
            if (count is < 0 or > BlocksPerChannel)
            {
                throw new InvalidDataException("Invalid DMA block count.");
            }
            _blockCounts[channel] = count;
            for (int slot = 0; slot < count; slot++)
            {
                ref DmaBlock block = ref _blocks[(channel * BlocksPerChannel) + slot];
                block = new DmaBlock(archive.U32(block.Source), archive.U32(block.Destination), archive.U32(block.Length));
                if (block.Length == 0)
                {
                    throw new InvalidDataException("Invalid DMA block length.");
                }
            }
        }
    }

    private int PacedChannel(uint destination)
    {
        for (int channel = 0; channel < _blockCounts.Length; channel++)
        {
            if (IsPaced(channel) && _blocks[channel * BlocksPerChannel].Destination == destination
                && (registers[ControlRegister(channel)] & EnableBit) != 0)
            {
                return channel;
            }
        }
        return -1;
    }

    private bool IsPaced(int channel)
    {
        return PacedDestination is { } paced && _blockCounts[channel] != 0
            && (registers[ControlRegister(channel)] & ExternalMode) != 0
            && paced(_blocks[channel * BlocksPerChannel].Destination);
    }

    private void TrackBlocks(int channel, int register, ushort old, ushort value)
    {
        if (register == 3)
        {
            QueueBlock(channel);
        }
        else if (register == 0)
        {
            // Firmware programs both blocks, resets the channel and only then
            // enables it, so a reset keeps them; disabling a running channel
            // abandons what it had left.
            bool stopped = (old & EnableBit) != 0 && (value & EnableBit) == 0;
            SetBlockCount(channel, stopped ? 0 : _blockCounts[channel]);
        }
    }

    // The low length word completes a block; a third block replaces the waiting one.
    private void QueueBlock(int channel)
    {
        DmaBlock block = ProgrammedBlock(channel);
        if (block.Length == 0)
        {
            return;
        }
        int slot = Math.Min(_blockCounts[channel], BlocksPerChannel - 1);
        _blocks[(channel * BlocksPerChannel) + slot] = block;
        SetBlockCount(channel, slot + 1);
    }

    private void FinishBlock(int channel, ushort mode)
    {
        int first = channel * BlocksPerChannel;
        _blocks[first] = _blocks[first + 1];
        SetBlockCount(channel, _blockCounts[channel] - 1);
        if (_blockCounts[channel] == 0)
        {
            registers[ControlRegister(channel)] &= unchecked((ushort)~EnableBit);
        }
        registers[Status] |= (ushort)(1 << channel);
        Completed?.Invoke(channel, mode);
    }

    private void SetBlockCount(int channel, int count)
    {
        _blockCounts[channel] = count;
        ref ushort control = ref registers[ControlRegister(channel)];
        control = count == BlocksPerChannel
            ? (ushort)(control | DoubleBufferFull)
            : (ushort)(control & ~DoubleBufferFull);
    }
}
