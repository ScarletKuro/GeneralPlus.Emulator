// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.External;

/// <summary>
/// A 24C02 (256 bytes), 24C04 (512 bytes), 24C08 (1 KiB) or 24C16 (2 KiB) I²C EEPROM: the low device
/// address bits select a 256-byte block, and writes wrap within pages of 8 bytes on the 24C02 and 16 on the others.
/// </summary>
public sealed class SerialEeprom
{
    /// <summary>The largest supported size in bytes.</summary>
    public const int MaximumSize = 2048;

    private const int DeviceAddress = 0x50;
    private const int BlockSize = 256;

    private readonly byte[] _data;
    private readonly int _pageSize;
    private readonly I2cRegisterSlave _bus;
    private int _pointer;

    /// <summary>Whether a device of this many bytes is modelled.</summary>
    public static bool IsSupportedSize(int size) => size is BlockSize or 512 or 1024 or MaximumSize;

    /// <summary>Copies the initial contents. Writes stay in memory.</summary>
    /// <param name="image">The contents, whose length selects the device.</param>
    /// <exception cref="InvalidDataException">No supported device has this size.</exception>
    public SerialEeprom(ReadOnlySpan<byte> image)
    {
        if (!IsSupportedSize(image.Length))
        {
            throw new InvalidDataException("Expected a 256-byte, 512-byte, 1024-byte or 2048-byte EEPROM image.");
        }
        _data = image.ToArray();
        _pageSize = image.Length == BlockSize ? 8 : 16;
        _bus = new I2cRegisterSlave(DeviceAddress, Read, Write, Select, SetPointer);
    }

    /// <summary>Current contents for save export.</summary>
    public ReadOnlySpan<byte> Contents => _data;

    /// <summary>Bytes presented to the host.</summary>
    public long Reads { get; private set; }

    /// <summary>Data bytes received from the host.</summary>
    public long Writes { get; private set; }

    /// <summary>Updates the bus lines and returns the resolved data level.</summary>
    public bool Update(bool clock, bool data)
    {
        _bus.Update(clock, data);
        return data && !_bus.PullDataLow;
    }

    /// <summary>The transfer in progress; the contents are persistent storage and saved apart from it.</summary>
    internal void ArchiveTransfer(SessionArchive archive)
    {
        _bus.Archive(archive);
        _pointer = archive.I32(_pointer);
        Reads = archive.I64(Reads);
        Writes = archive.I64(Writes);
        if ((uint)_pointer >= _data.Length)
        {
            throw new InvalidDataException("Invalid EEPROM address.");
        }
    }

    private bool Select(byte address)
    {
        int block = address - DeviceAddress;
        if ((uint)block >= _data.Length / BlockSize)
        {
            return false;
        }
        _pointer = (block * BlockSize) + (_pointer % BlockSize);
        return true;
    }

    private void SetPointer(byte offset) => _pointer = (_pointer / BlockSize * BlockSize) + offset;

    private byte Read(byte register)
    {
        Reads++;
        byte value = _data[_pointer];
        _pointer = (_pointer + 1) % _data.Length;
        return value;
    }

    private void Write(byte register, byte value)
    {
        Writes++;
        _data[_pointer] = value;
        _pointer = (_pointer / _pageSize * _pageSize) + ((_pointer + 1) % _pageSize);
    }
}
