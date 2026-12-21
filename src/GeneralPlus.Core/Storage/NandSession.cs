// SPDX-License-Identifier: GPL-2.0-or-later
using System.Security.Cryptography;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.External;

namespace GeneralPlus.Core.Storage;

/// <summary>Read-only NAND with battery-independent serial storage. Each open starts firmware anew.</summary>
public sealed class NandSession
{
    private static ReadOnlySpan<byte> Magic => "GPEEPROM1"u8;
    private const int Size = 1024;
    private readonly byte[] _hash;
    private readonly string? _savePath;

    /// <summary>Machine executing the NAND firmware.</summary>
    public Gpl16238B Machine { get; }

    /// <summary>External serial storage. The board supplies its pin wiring.</summary>
    public Ft24c08a Eeprom { get; }

    /// <summary>Starts with an erased chip, a raw EEPROM import or a ROM-bound save.</summary>
    public NandSession(ReadOnlyMemory<byte> image, byte[]? save)
    {
        Machine = new Gpl16238B(image);
        _hash = SHA256.HashData(image.Span);
        int prefix = Magic.Length + _hash.Length;
        if (save is null)
        {
            save = new byte[Size];
            Array.Fill(save, (byte)0xff);
        }
        if (save.Length == Size)
        {
            Eeprom = new Ft24c08a(save);
            return;
        }
        if (save.Length != prefix + Size || !save.AsSpan().StartsWith(Magic)
            || !save.AsSpan(Magic.Length, _hash.Length).SequenceEqual(_hash))
        {
            throw new InvalidDataException("Expected a matching NAND save or a raw 1 KiB EEPROM.");
        }
        Eeprom = new Ft24c08a(save.AsSpan(prefix));
    }

    private NandSession(CartridgeFile cartridge, byte[]? save, string? path) : this(cartridge.Image, save)
    {
        _savePath = path;
    }

    /// <summary>Uses the adjacent .eeprom as a read-only seed until a save exists.</summary>
    public static NandSession OpenFile(CartridgeFile cartridge, string? savePath)
    {
        string seed = Path.ChangeExtension(cartridge.SourcePath, ".eeprom");
        string? path = string.IsNullOrEmpty(savePath) ? null : Path.GetFullPath(savePath);
        if (path is not null)
        {
            PersistentSession.ProtectSources(seed, cartridge.SourcePath, path);
        }
        string source = File.Exists(path) ? path : seed;
        if (File.Exists(source) && new FileInfo(source).Length > Magic.Length + SHA256.HashSizeInBytes + Size)
        {
            throw new InvalidDataException("Invalid NAND save size.");
        }
        return new NandSession(cartridge, File.Exists(source) ? File.ReadAllBytes(source) : null, path);
    }

    /// <summary>Captures EEPROM contents and their cartridge identity.</summary>
    public byte[] Capture()
    {
        byte[] container = new byte[Magic.Length + _hash.Length + Size];
        Magic.CopyTo(container);
        _hash.CopyTo(container, Magic.Length);
        Eeprom.Contents.CopyTo(container.AsSpan(Magic.Length + _hash.Length));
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
