// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/machine.cpp; GPL951xx reference copyright David Haywood.

namespace GeneralPlus.Core.External;

/// <summary>
/// Serial NOR flash holding the game image and saves: JEDEC ID, status and
/// configuration, read, page program and sector/block erase commands, plus
/// the word reads of the SoC's XIP window.
/// </summary>
public sealed partial class SpiFlash
{
    /// <summary>
    /// Density in bytes assumed when no image is loaded, used by absent-flash
    /// reference tests; loaded chips use their image size.
    /// </summary>
    public const int Capacity = 0x800000;

    /// <summary>Largest supported image: 32 MiB.</summary>
    public const int MaximumCapacity = 0x2000000;
    private readonly byte[] _data;

    /// <summary>Called after an erase, program or image load changes the flash contents, with the byte offset and count changed.</summary>
    internal Action<int, int>? ContentsChanged { get; set; }
    private byte _command;
    private uint _position;
    private uint _address;
    private bool _writeEnabled;
    private byte _status;
    private byte _configuration;

    /// <summary>Whether an erase or program has changed the contents since the image was loaded.</summary>
    public bool Dirty { get; private set; }

    /// <summary>First JEDEC ID byte, which also selects vendor-specific register commands.</summary>
    public byte ManufacturerId { get; set; } = 0xc2;

    /// <summary>Second JEDEC ID byte; the third reports the capacity as log2 of its size in bytes.</summary>
    public byte MemoryType { get; set; } = 0x20;

    /// <summary>The live flash contents, changed in place by erase and program commands.</summary>
    public ReadOnlyMemory<byte> Data { get; }

    /// <summary>Byte address mask of the chip; addresses wrap at its capacity.</summary>
    public uint AddressMask => (uint)(_data.Length == 0 ? Capacity : _data.Length) - 1;

    /// <summary>Whether a size in bytes is a power of two from 1 MiB to <see cref="MaximumCapacity"/>.</summary>
    /// <param name="size">Image size in bytes.</param>
    public static bool IsSupportedCapacity(long size)
    {
        return size >= 0x100000 && size <= MaximumCapacity && (size & (size - 1)) == 0;
    }

    private bool Programming => _command is 2 or 0x12;

    /// <summary>Whether the next byte clocked is one the chip answers with, whatever is sent for it.</summary>
    internal bool Answering => _command switch
    {
        0x05 or 0x15 or 0x35 or 0x9f => true,
        0x03 or 0x3b or 0x6b or 0xbb or 0xeb or 0x13 or 0x3c or 0x6c or 0xbc or 0xec => _position >= AddressByteCount(_command),
        // A dummy byte follows the address.
        0x0b or 0x0c => _position > AddressByteCount(_command),
        _ => false
    };

    internal static int AddressByteCount(byte command)
    {
        return command switch
        {
            0x13 or 0x0c or 0x3c or 0x6c or 0xbc or 0xec => 4,
            0x12 or 0x21 or 0xdc => 4,
            _ => 3
        };
    }

    /// <summary>Create a chip holding a copy of an image.</summary>
    /// <param name="image">Initial contents with a supported capacity, or empty for absent flash that reads as 0xff.</param>
    /// <param name="removable">Allow small serial-flash cards down to 128 KiB.</param>
    public SpiFlash(ReadOnlySpan<byte> image = default, bool removable = false)
    {
        bool valid = removable
            ? image.Length >= 0x20000 && image.Length <= MaximumCapacity && (image.Length & (image.Length - 1)) == 0
            : IsSupportedCapacity(image.Length);
        if (!image.IsEmpty && !valid)
        {
            throw new ArgumentException("SPI flash images must have a power-of-two size from 1 to 32 MiB.", nameof(image));
        }

        _data = image.ToArray();
        Data = _data;
    }

    /// <summary>A snapshot of the command state, for diagnostics and tests.</summary>
    public SpiFlashState CaptureState()
    {
        return new SpiFlashState(
            _command,
            _position,
            _address,
            _writeEnabled,
            _status,
            _configuration,
            Dirty);
    }

    /// <summary>
    /// End any command in progress and clear the write-enable latch; contents,
    /// the dirty flag and the status and configuration registers are kept.
    /// </summary>
    public void Reset()
    {
        // Machine::reset preserves the flash contents, dirty bit and status/configuration.
        _command = 0;
        _position = 0;
        _address = 0;
        _writeEnabled = false;
    }

    /// <summary>
    /// Select the chip with a new command byte; write enable (0x06) and write
    /// disable (0x04) take effect immediately. A new command means chip select
    /// went high after the previous one: a page program that received data
    /// then completes, which clears write enable.
    /// </summary>
    /// <param name="command">SPI flash command opcode.</param>
    public void Begin(byte command)
    {
        if (Programming && _position > AddressByteCount(_command))
        {
            _writeEnabled = false;
        }
        _command = command;
        _position = 0;
        _address = 0;

        if (command == 6)
        {
            _writeEnabled = true;
        }
        if (command == 4)
        {
            _writeEnabled = false;
        }
    }

    /// <summary>Clock one byte of the current command through the chip.</summary>
    /// <param name="value">Byte sent to the chip: an address, program or register byte, or a dummy byte.</param>
    /// <returns>Byte returned by the chip; 0 while it is receiving address or write data.</returns>
    public byte Transfer(byte value)
    {
        if (_command == 0x9f)
        {
            uint index = _position++ % 3;
            return index switch
            {
                0 => ManufacturerId,
                1 => MemoryType,
                _ => (byte)System.Numerics.BitOperations.Log2(AddressMask + 1)
            };
        }
        if (_command == 0x05)
        {
            return (byte)(_status | (_writeEnabled ? 2 : 0));
        }
        if (_command == 0x15)
        {
            return _configuration;
        }
        if (_command == 0x01)
        {
            if (_writeEnabled)
            {
                if (_position++ == 0)
                {
                    _status = (byte)(value & 0xfc);
                }
                else
                {
                    _configuration = value;
                    _writeEnabled = false;
                }
            }

            return 0;
        }
        if (_command == 0x35)
        {
            return ManufacturerId == 0xc8 ? _configuration : (byte)0;
        }
        if (_command == 0x31)
        {
            if (_writeEnabled)
            {
                _configuration = value;
                _writeEnabled = false;
            }
            return 0;
        }

        if (_command is not (0x03 or 0x0b or 0x3b or 0x6b or 0xbb or 0xeb or 2 or 0x20 or 0xd8
            or 0x13 or 0x0c or 0x3c or 0x6c or 0xbc or 0xec or 0x12 or 0x21 or 0xdc))
        {
            return 0;
        }

        int addressBytes = AddressByteCount(_command);
        if (_position++ < addressBytes)
        {
            _address = ((_address << 8) | value) & AddressMask;
            if (_position == addressBytes && _writeEnabled && _command is 0x20 or 0x21 or 0xd8 or 0xdc)
            {
                int size = _command is 0x20 or 0x21 ? 4096 : 65536;
                if (_data.Length != 0)
                {
                    int start = (int)_address & ~(size - 1);
                    _data.AsSpan(start, size).Fill(255);
                    ContentsChanged?.Invoke(start, size);
                }

                Dirty = true;
                _writeEnabled = false;
            }

            return 0;
        }

        if (Programming && _writeEnabled)
        {
            if (_data.Length != 0)
            {
                _data[_address] &= value;
                ContentsChanged?.Invoke((int)_address, 1);
            }

            _address = (_address & ~255u) | ((_address + 1) & 255);
            Dirty = true;
            return 0;
        }

        if (_command is 0x0b or 0x0c && _position == addressBytes + 1)
        {
            return 0;
        }
        if (_data.Length == 0)
        {
            return 0xff;
        }

        byte result = _data[_address];
        _address = (_address + 1) & AddressMask;
        return result;
    }

    /// <summary>XIP read of a little-endian word, wrapping at the chip's capacity; 0xffff for absent flash.</summary>
    /// <param name="byteAddress">Byte address of the low byte.</param>
    public ushort ReadWord(uint byteAddress)
    {
        if (_data.Length == 0)
        {
            return 0xffff;
        }

        uint low = byteAddress & AddressMask;
        uint high = (low + 1) & AddressMask;
        return (ushort)(_data[low] | (_data[high] << 8));
    }
}
