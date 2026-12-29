// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.External;

/// <summary>Read side of an 8-bit NAND with 512 data bytes and 16 spare bytes per page.</summary>
internal sealed class SmallPageNand
{
    internal static ReadOnlySpan<byte> Signature => "PGandnandn"u8;
    internal const int DataSize = 512;
    internal const int PageSize = DataSize + 16;
    private readonly ReadOnlyMemory<byte> _image;
    private byte _command;
    private int _column;
    private int _page;

    internal SmallPageNand(ReadOnlyMemory<byte> image)
    {
        if (image.IsEmpty || image.Length % PageSize != 0 || image.Length > 131072 * PageSize)
        {
            throw new InvalidDataException("Expected raw NAND pages of 512 + 16 bytes, up to 64 MiB of data.");
        }
        _image = image;
    }

    internal ReadOnlySpan<byte> Image => _image.Span;

    internal int PageCount => _image.Length / PageSize;

    internal (byte Command, int Page, int Column) Position => (_command, _page, _column);

    internal ReadOnlySpan<byte> Data(int page) => _image.Span.Slice(page * PageSize, DataSize);

    /// <summary>The reset command, with the page address cleared as after power-on.</summary>
    internal void Reset()
    {
        Command(0xff);
        _page = 0;
    }

    internal void Command(byte command)
    {
        _command = command;
        _column = 0;
    }

    internal void Address(uint address)
    {
        _page = (int)(address >> 8);
        _column = (byte)address + (_command switch
        {
            0x01 => 256,
            0x50 => DataSize,
            _ => 0
        });
    }

    internal void Archive(SessionArchive archive)
    {
        _command = archive.U8(_command);
        _column = archive.I32(_column);
        _page = archive.I32(_page);
        if (_column < 0 || _page < 0)
        {
            throw new InvalidDataException("Invalid NAND address.");
        }
    }

    internal byte Read()
    {
        if (_command == 0x90)
        {
            // GPR27P512A manufacturer and device IDs.
            return _column++ switch { 0 => 0xc2, 1 => 0x76, _ => 0xff };
        }
        if (_command == 0x70)
        {
            return 0xc0;
        }
        if (_command is not (0 or 1 or 0x50) || _page >= PageCount || _column >= PageSize)
        {
            return 0xff;
        }
        return _image.Span[(_page * PageSize) + _column++];
    }

    /// <summary>Reads two bytes for each word, the low one first.</summary>
    internal void ReadWords(Span<ushort> words)
    {
        int copied = 0;
        if (_command is 0 or 1 or 0x50 && _page < PageCount && _column < PageSize)
        {
            copied = Math.Min(words.Length, (PageSize - _column) / 2);
            // Words are little-endian in memory, as on every supported host.
            _image.Span.Slice((_page * PageSize) + _column, copied * 2).CopyTo(MemoryMarshal.AsBytes(words));
            _column += copied * 2;
        }
        foreach (ref ushort word in words[copied..])
        {
            word = (ushort)(Read() | (Read() << 8));
        }
    }
}
