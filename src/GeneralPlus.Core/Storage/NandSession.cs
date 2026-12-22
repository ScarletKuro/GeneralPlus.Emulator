// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Security.Cryptography;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.External;

namespace GeneralPlus.Core.Storage;

/// <summary>
/// Read-only NAND with a separate serial EEPROM, saved as described in
/// docs/SAVE_FORMAT.md. Each open starts firmware anew.
/// </summary>
public sealed class NandSession
{
    private const int Version = 1;
    private const int HeaderSize = 48;
    private const int DigestSize = SHA256.HashSizeInBytes;
    private const int EepromSize = 1024;
    private const int SaveSize = HeaderSize + EepromSize + DigestSize;
    private static ReadOnlySpan<byte> Magic => "GPLNAND\0"u8;
    private readonly byte[] _romHash;
    private readonly string? _savePath;

    /// <summary>Machine executing the NAND firmware.</summary>
    public Gpl16238B Machine { get; }

    /// <summary>External serial storage. The board supplies its pin wiring.</summary>
    public Ft24c08a Eeprom { get; }

    /// <summary>Starts with a save of the same cartridge, or an erased EEPROM without one.</summary>
    /// <exception cref="InvalidDataException">The save is damaged, of another version or for another cartridge.</exception>
    public NandSession(ReadOnlyMemory<byte> image, byte[]? save)
    {
        Machine = new Gpl16238B(image);
        _romHash = SHA256.HashData(image.Span);
        Eeprom = new Ft24c08a(save is null ? Erased() : Decode(save));
    }

    private static byte[] Erased()
    {
        var contents = new byte[EepromSize];
        Array.Fill(contents, (byte)0xff);
        return contents;
    }

    private ReadOnlySpan<byte> Decode(ReadOnlySpan<byte> save)
    {
        if (save.Length != SaveSize || !save.StartsWith(Magic))
        {
            throw new InvalidDataException("The file is not a NAND save.");
        }
        if (!save[^DigestSize..].SequenceEqual(SHA256.HashData(save[..^DigestSize])))
        {
            throw new InvalidDataException("The NAND save is damaged.");
        }
        int version = BinaryPrimitives.ReadInt32LittleEndian(save[8..]);
        if (version != Version || BinaryPrimitives.ReadInt32LittleEndian(save[12..]) != EepromSize)
        {
            throw new InvalidDataException($"Unsupported NAND save version {version}.");
        }
        if (!save.Slice(16, DigestSize).SequenceEqual(_romHash))
        {
            throw new InvalidDataException("The NAND save belongs to a different cartridge.");
        }
        return save.Slice(HeaderSize, EepromSize);
    }

    private NandSession(CartridgeFile cartridge, byte[]? save, string? path) : this(cartridge.Image, save)
    {
        _savePath = path;
    }

    /// <summary>Opens the save when it exists, and later saves to the same path.</summary>
    public static NandSession OpenFile(CartridgeFile cartridge, string? savePath)
    {
        string? path = string.IsNullOrEmpty(savePath) ? null : Path.GetFullPath(savePath);
        if (path is not null)
        {
            SpiSession.ProtectSources(null, cartridge.SourcePath, path);
        }
        if (!File.Exists(path))
        {
            return new NandSession(cartridge, null, path);
        }
        if (new FileInfo(path).Length != SaveSize)
        {
            throw new InvalidDataException("Invalid NAND save size.");
        }
        return new NandSession(cartridge, File.ReadAllBytes(path), path);
    }

    /// <summary>Captures EEPROM contents and their cartridge identity.</summary>
    public byte[] Capture() => Encode(_romHash, Eeprom.Contents);

    /// <summary>Builds a save of a cartridge from its 1 KiB EEPROM contents.</summary>
    /// <exception cref="InvalidDataException">The contents have another size.</exception>
    public static byte[] CreateSave(ReadOnlySpan<byte> image, ReadOnlySpan<byte> eeprom)
    {
        if (eeprom.Length != EepromSize)
        {
            throw new InvalidDataException("Expected a 1024-byte EEPROM image.");
        }
        return Encode(SHA256.HashData(image), eeprom);
    }

    private static byte[] Encode(ReadOnlySpan<byte> romHash, ReadOnlySpan<byte> eeprom)
    {
        byte[] container = new byte[SaveSize];
        Magic.CopyTo(container);
        BinaryPrimitives.WriteInt32LittleEndian(container.AsSpan(8), Version);
        BinaryPrimitives.WriteInt32LittleEndian(container.AsSpan(12), EepromSize);
        romHash.CopyTo(container.AsSpan(16));
        eeprom.CopyTo(container.AsSpan(HeaderSize));
        SHA256.HashData(container.AsSpan(0, SaveSize - DigestSize), container.AsSpan(SaveSize - DigestSize));
        return container;
    }

    /// <summary>Atomically stores the current EEPROM when a file destination was provided.</summary>
    public void Save()
    {
        if (_savePath is not null)
        {
            AtomicFile.Write(_savePath, Capture());
        }
    }
}
