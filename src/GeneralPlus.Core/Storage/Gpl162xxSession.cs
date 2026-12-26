// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Storage;

/// <summary>
/// A read-only GPL162xx cartridge, with a serial EEPROM on boards that keep
/// progress, saved with the running machine as described in docs/SAVE_FORMAT.md.
/// </summary>
public sealed class Gpl162xxSession : ICartridgeSession
{
    private const int Version = 1;
    private const int HeaderSize = 48;
    private const int DigestSize = SHA256.HashSizeInBytes;
    private const int CompressionSlice = 64 * 1024;
    private const int MinimumSaveSize = HeaderSize + DigestSize;
    // Deflate adds a few bytes per block to data it cannot compress.
    private const int MaximumSaveSize = MinimumSaveSize + SerialEeprom.MaximumSize + sizeof(int) + Gpl162xx.MaximumCheckpointSize + 65536;
    /// <summary>Where the header holds the SHA-256 of the cartridge image.</summary>
    internal const int SourceHashOffset = 16;

    internal static ReadOnlySpan<byte> Magic => "GPLNAND\0"u8;
    private readonly byte[] _romHash;
    private readonly string? _savePath;
    private readonly byte[] _checkpoint;

    /// <summary>Machine executing the cartridge's firmware.</summary>
    public Gpl162xx Machine { get; }

    IMachine ICartridgeSession.Machine => Machine;

    /// <summary>The board's serial storage, whose pin wiring it supplies; null on a board without.</summary>
    public SerialEeprom? Eeprom { get; }

    private ReadOnlySpan<byte> Storage => Eeprom is null ? default : Eeprom.Contents;

    /// <inheritdoc/>
    public string? LastRestoreError { get; private set; }

    /// <summary>Starts with a save of the same cartridge, or with erased storage without one.</summary>
    /// <param name="image">The original dump.</param>
    /// <param name="format">What the cartridge boots from: NAND or a ROM.</param>
    /// <param name="eepromSize">Bytes in the board's serial EEPROM, or 0 without one.</param>
    /// <param name="save">An existing save, or null.</param>
    /// <param name="fingerprint">The dump's hashes where they are known, or null.</param>
    /// <exception cref="InvalidDataException">The save is damaged, of another version or for another cartridge.</exception>
    public Gpl162xxSession(ReadOnlyMemory<byte> image, CartridgeFormat format, int eepromSize, byte[]? save, RomFingerprint? fingerprint = null)
    {
        Machine = new Gpl162xx(image, format);
        _romHash = RomFingerprint.Sha256Of(image.Span, fingerprint);
        _checkpoint = [];
        if (save is not null)
        {
            Validate(save, eepromSize);
            _checkpoint = Decompress(save.AsSpan((HeaderSize + eepromSize)..^DigestSize));
        }
        if (eepromSize != 0)
        {
            Eeprom = new SerialEeprom(save is null ? Erased(eepromSize) : save.AsSpan(HeaderSize, eepromSize));
        }
    }

    private Gpl162xxSession(CartridgeFile cartridge, CartridgeFormat format, int eepromSize, byte[]? save, string? path)
        : this(cartridge.Image, format, eepromSize, save)
    {
        _savePath = path;
    }

    /// <summary>Opens the save when it exists, and later saves to the same path.</summary>
    public static Gpl162xxSession OpenFile(CartridgeFile cartridge, CartridgeFormat format, int eepromSize, string? savePath)
    {
        string? path = string.IsNullOrEmpty(savePath) ? null : Path.GetFullPath(savePath);
        if (path is not null)
        {
            SpiSession.ProtectSources(null, cartridge.SourcePath, path);
        }
        if (!File.Exists(path))
        {
            return new Gpl162xxSession(cartridge, format, eepromSize, null, path);
        }
        // Refuse an implausible size before reading it.
        if (new FileInfo(path).Length is < MinimumSaveSize or > MaximumSaveSize)
        {
            throw new InvalidDataException("Invalid save size for this cartridge.");
        }
        return new Gpl162xxSession(cartridge, format, eepromSize, File.ReadAllBytes(path), path);
    }

    /// <inheritdoc/>
    /// <remarks>The board must already be wired: the state includes a transfer with its EEPROM.</remarks>
    public bool RestoreSession()
    {
        LastRestoreError = null;
        if (_checkpoint.Length == 0)
        {
            return false;
        }
        bool restored = Machine.TryRestoreCheckpoint(_checkpoint, out string? error);
        LastRestoreError = error;
        return restored;
    }

    /// <inheritdoc/>
    public SaveCapture CaptureSave(long hostSeconds)
    {
        byte[] checkpoint = Machine.CaptureCheckpoint();
        return new SaveCapture(Encode(CreateHeader(_romHash, Storage, checkpoint.Length), checkpoint));
    }

    /// <inheritdoc/>
    public byte[] CreateSaveContainer(long hostSeconds) => CaptureSave(hostSeconds).Finish();

    /// <inheritdoc/>
    public void SaveSession(long hostSeconds)
    {
        if (_savePath is not null)
        {
            StoreSave(CreateSaveContainer(hostSeconds));
        }
    }

    /// <inheritdoc/>
    public void StoreSave(byte[] container)
    {
        if (_savePath is not null)
        {
            AtomicFile.Write(_savePath, container);
        }
    }

    /// <summary>Builds a save of a cartridge from its EEPROM contents; the firmware starts anew with it.</summary>
    /// <exception cref="InvalidDataException">The contents have a size no board uses.</exception>
    public static byte[] CreateSave(ReadOnlySpan<byte> image, ReadOnlySpan<byte> eeprom)
    {
        if (!SerialEeprom.IsSupportedSize(eeprom.Length))
        {
            throw new InvalidDataException("Expected a 512-byte or 1024-byte EEPROM image.");
        }
        byte[] header = CreateHeader(SHA256.HashData(image), eeprom, 0);
        return [.. header, .. SHA256.HashData(header)];
    }

    /// <summary>The uncompressed start of a save; the length of a checkpoint is written only if there is one.</summary>
    private static byte[] CreateHeader(ReadOnlySpan<byte> romHash, ReadOnlySpan<byte> eeprom, int checkpointLength)
    {
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        writer.Write(Magic);
        writer.Write(Version);
        writer.Write(eeprom.Length);
        writer.Write(romHash);
        writer.Write(eeprom);
        if (checkpointLength != 0)
        {
            writer.Write(checkpointLength);
        }
        return output.ToArray();
    }

    private static IEnumerable<byte[]?> Encode(byte[] header, byte[] checkpoint)
    {
        foreach (byte[]? step in CheckpointFile.HashState(checkpoint))
        {
            yield return step;
        }
        // External memory is megabytes: favour time over size.
        foreach (byte[]? step in ContainerCompression.Encode(header, [checkpoint], CompressionLevel.Fastest, CompressionSlice))
        {
            yield return step;
        }
    }

    private void Validate(ReadOnlySpan<byte> save, int storageSize)
    {
        if (save.Length < MinimumSaveSize + storageSize || save.Length > MaximumSaveSize || !save.StartsWith(Magic))
        {
            throw new InvalidDataException("The file is not a save for this kind of cartridge.");
        }
        if (!save[^DigestSize..].SequenceEqual(SHA256.HashData(save[..^DigestSize])))
        {
            throw new InvalidDataException("The save is damaged.");
        }
        int version = BinaryPrimitives.ReadInt32LittleEndian(save[8..]);
        if (version != Version)
        {
            throw new InvalidDataException($"Unsupported save version {version}.");
        }
        if (!save.Slice(16, DigestSize).SequenceEqual(_romHash))
        {
            throw new InvalidDataException("The save belongs to a different cartridge.");
        }
        if (BinaryPrimitives.ReadInt32LittleEndian(save[12..]) != storageSize)
        {
            throw new InvalidDataException("The save was made on a board with other storage.");
        }
    }

    private static byte[] Decompress(ReadOnlySpan<byte> section)
    {
        if (section.IsEmpty)
        {
            return [];
        }
        int length = section.Length < sizeof(int) ? 0 : BinaryPrimitives.ReadInt32LittleEndian(section);
        if (length is <= 0 or > Gpl162xx.MaximumCheckpointSize)
        {
            throw new InvalidDataException("Invalid save checkpoint length.");
        }
        var checkpoint = new byte[length];
        using var input = new MemoryStream(section[sizeof(int)..].ToArray(), writable: false);
        using var decompressor = new DeflateStream(input, CompressionMode.Decompress);
        try
        {
            decompressor.ReadExactly(checkpoint);
        }
        catch (EndOfStreamException exception)
        {
            throw new InvalidDataException("The save checkpoint is incomplete.", exception);
        }
        if (decompressor.ReadByte() != -1)
        {
            throw new InvalidDataException("Save expands beyond its declared length.");
        }
        return checkpoint;
    }

    private static byte[] Erased(int size)
    {
        var contents = new byte[size];
        Array.Fill(contents, (byte)0xff);
        return contents;
    }
}
