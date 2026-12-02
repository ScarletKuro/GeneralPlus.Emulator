// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/machine.cpp; GPL951xx reference copyright David Haywood.

namespace GeneralPlus.Core.Hardware;

public sealed partial class SpiFlash
{
    // Default density for absent-flash reference tests; loaded chips use their image size.
    public const int Capacity = 0x800000;
    public const int MaximumCapacity = 0x2000000;
    private readonly byte[] _data;

    /// <summary>Called after an erase, program or image load changes the flash contents.</summary>
    internal Action? ContentsChanged { get; set; }
    private byte _command;
    private uint _position;
    private uint _address;
    private bool _writeEnabled;
    private byte _status;
    private byte _configuration;

    public bool Dirty { get; private set; }
    public byte ManufacturerId { get; set; } = 0xc2;
    public byte MemoryType { get; set; } = 0x20;
    public ReadOnlyMemory<byte> Data { get; }
    public uint AddressMask => (uint)(_data.Length == 0 ? Capacity : _data.Length) - 1;

    public static bool IsSupportedCapacity(long size)
    {
        return size >= 0x100000 && size <= MaximumCapacity && (size & (size - 1)) == 0;
    }

    internal static int AddressByteCount(byte command)
    {
        return command switch
        {
            0x13 or 0x0c or 0x3c or 0x6c or 0xbc or 0xec => 4,
            0x12 or 0x21 or 0xdc => 4,
            _ => 3
        };
    }

    public SpiFlash(ReadOnlySpan<byte> image = default)
    {
        if (!image.IsEmpty && !IsSupportedCapacity(image.Length))
        {
            throw new ArgumentException("SPI flash images must have a power-of-two size from 1 to 32 MiB.", nameof(image));
        }

        _data = image.ToArray();
        Data = _data;
    }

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

    public void Reset()
    {
        // Machine::reset preserves the flash contents, dirty bit and status/configuration.
        _command = 0;
        _position = 0;
        _address = 0;
        _writeEnabled = false;
    }

    public void Begin(byte command)
    {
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
                    if (ManufacturerId == 0xc8)
                    {
                        _status = (byte)(value & 0xfc);
                    }
                    else
                    {
                        _configuration = value;
                    }
                }
                else
                {
                    if (ManufacturerId == 0xc8)
                    {
                        _configuration = value;
                    }
                    else
                    {
                        _status = (byte)(value & 0xfc);
                    }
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
                    ContentsChanged?.Invoke();
                }

                Dirty = true;
                _writeEnabled = false;
            }

            return 0;
        }

        if (_command is 2 or 0x12 && _writeEnabled)
        {
            if (_data.Length != 0)
            {
                _data[_address] &= value;
                ContentsChanged?.Invoke();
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
