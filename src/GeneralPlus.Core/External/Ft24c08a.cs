// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.External;

/// <summary>1 KiB I²C EEPROM with two block address bits and 16-byte page writes.</summary>
public sealed class Ft24c08a
{
    /// <summary>Size of the memory in bytes.</summary>
    public const int Capacity = 1024;

    private readonly byte[] _data;
    private readonly I2cRegisterSlave _bus;
    private int _pointer;

    /// <summary>Copies the initial contents. Writes stay in memory.</summary>
    public Ft24c08a(ReadOnlySpan<byte> image)
    {
        if (image.Length != Capacity)
        {
            throw new InvalidDataException("Expected a 1024-byte EEPROM image.");
        }
        _data = image.ToArray();
        _bus = new I2cRegisterSlave(0x50, Read, Write, Select, SetPointer);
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
        if (_pointer is < 0 or > 1023)
        {
            throw new InvalidDataException("Invalid EEPROM address.");
        }
    }

    private bool Select(byte address)
    {
        if (address is < 0x50 or > 0x53)
        {
            return false;
        }
        _pointer = ((address & 3) << 8) | (_pointer & 255);
        return true;
    }

    private void SetPointer(byte offset) => _pointer = (_pointer & 0x300) | offset;

    private byte Read(byte register)
    {
        Reads++;
        byte value = _data[_pointer];
        _pointer = (_pointer + 1) & 1023;
        return value;
    }

    private void Write(byte register, byte value)
    {
        Writes++;
        _data[_pointer] = value;
        _pointer = (_pointer & ~15) | ((_pointer + 1) & 15);
    }
}
