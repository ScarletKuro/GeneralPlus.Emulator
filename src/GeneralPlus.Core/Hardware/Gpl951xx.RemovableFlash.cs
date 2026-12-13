// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Hardware;

public sealed partial class Gpl951xx
{
    private int _spi0SelectPort = -1;
    private int _spi0SelectBit;
    private bool _spi0SelectActiveLow = true;
    private bool _spi0Selected;
    private bool _spi0Command;
    private readonly Queue<byte> _spi0Receive = new();

    /// <summary>The removable serial flash, or null when the slot is empty.</summary>
    public SpiFlash? RemovableFlash { get; private set; }
    /// <summary>Original image SHA-256, independent of subsequent card writes.</summary>
    public string RemovableFlashHash { get; private set; } = "";
    /// <summary>Player-facing filename of the inserted image.</summary>
    public string RemovableFlashName { get; private set; } = "";

    /// <summary>Connect the external SPI chip-select pin, or disconnect the slot with -1.</summary>
    public void ConfigureRemovableFlash(int port = -1, int bit = 0, bool activeLow = true)
    {
        if (port is < -1 or > 5 || bit is < 0 or > 15)
        {
            throw new ArgumentOutOfRangeException(nameof(port));
        }
        if (port == -1)
        {
            EjectRemovableFlash();
        }
        _spi0SelectPort = port;
        _spi0SelectBit = bit;
        _spi0SelectActiveLow = activeLow;
        UpdateSpi0Selection();
    }

    /// <summary>Insert a private writable copy; source files are never modified.</summary>
    public void InsertRemovableFlash(ReadOnlySpan<byte> image, string hash, string name)
    {
        if (_spi0SelectPort < 0)
        {
            throw new InvalidOperationException("This device has no card slot.");
        }
        if (hash.Length != 64 || !hash.All(Uri.IsHexDigit) || Encoding.UTF8.GetByteCount(name) > 1024)
        {
            throw new InvalidDataException("Invalid card identity.");
        }
        if (image.Length is < 0x20000 or > 0x400000)
        {
            throw new InvalidDataException("Card images must be between 128 KiB and 4 MiB.");
        }
        var flash = new SpiFlash(image, removable: true) { MemoryType = 0x23 };
        EjectRemovableFlash();
        RemovableFlash = flash;
        RemovableFlashHash = hash;
        RemovableFlashName = name;
    }

    /// <summary>Remove the card and discard the bus's pending response bytes.</summary>
    public void EjectRemovableFlash()
    {
        RemovableFlash = null;
        RemovableFlashHash = "";
        RemovableFlashName = "";
        _spi0Receive.Clear();
        _spi0Command = false;
    }

    private void UpdateSpi0Selection()
    {
        if (_spi0SelectPort < 0)
        {
            return;
        }
        uint address = (uint)(0x7860 + _spi0SelectPort * 8);
        ushort mask = (ushort)(1 << _spi0SelectBit);
        bool high = (_memory[address + 2] & mask) == 0 || (_memory[address + 1] & mask) != 0;
        bool selected = high != _spi0SelectActiveLow;
        if (selected != _spi0Selected)
        {
            _spi0Command = false;
            _spi0Selected = selected;
        }
    }

    private void ArchiveRemovableFlash(SessionArchive archive)
    {
        int port = archive.I32(_spi0SelectPort);
        int bit = archive.I32(_spi0SelectBit);
        bool activeLow = archive.Boolean(_spi0SelectActiveLow);
        bool selected = archive.Boolean(_spi0Selected);
        bool command = archive.Boolean(_spi0Command);
        int size = archive.I32(RemovableFlash?.Data.Length ?? 0);
        if (port is < 0 or > 5 || bit is < 0 or > 15 || size < 0x20000 || size > 0x400000
            || (size & (size - 1)) != 0)
        {
            throw new InvalidDataException("Invalid removable flash state.");
        }
        byte[] hash = archive.Reading ? new byte[32] : Convert.FromHexString(RemovableFlashHash);
        archive.Values(hash);
        int nameLength = archive.I32(Encoding.UTF8.GetByteCount(RemovableFlashName));
        if (nameLength is < 0 or > 1024)
        {
            throw new InvalidDataException("Invalid card filename length.");
        }
        byte[] name = archive.Reading ? new byte[nameLength] : Encoding.UTF8.GetBytes(RemovableFlashName);
        archive.Values(name);
        byte[] data = archive.Reading ? new byte[size] : RemovableFlash!.Data.ToArray();
        archive.Values(data);
        if (archive.Reading)
        {
            ConfigureRemovableFlash(port, bit, activeLow);
            InsertRemovableFlash(data, Convert.ToHexString(hash), Encoding.UTF8.GetString(name));
        }
        RemovableFlash!.ArchiveCommand(archive);
        int count = archive.I32(_spi0Receive.Count);
        if (count is < 0 or > 8)
        {
            throw new InvalidDataException("Invalid SPI receive FIFO.");
        }
        byte[] pending = archive.Reading ? new byte[count] : _spi0Receive.ToArray();
        archive.Values(pending);
        if (archive.Reading)
        {
            _spi0Selected = selected;
            _spi0Command = command;
            _spi0Receive.Clear();
            foreach (byte value in pending)
            {
                _spi0Receive.Enqueue(value);
            }
        }
    }
}
