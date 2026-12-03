// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.SaveMigration;

/// <summary>
/// Version 1 of the compact save container: the version 2 layout
/// (docs/SAVE_FORMAT.md) with a Brotli-compressed payload instead of Deflate.
/// The emulator reads only version 2, and Brotli is unavailable under
/// WebAssembly, so the conversion lives in this tool.
/// </summary>
public static class Version1Container
{
    private const int HeaderSize = 72;
    private const int DigestSize = 32;
    private const int VersionOffset = 8;
    private const int PayloadLengthOffset = 36;
    private const int CurrentVersion = 2;
    // Above any real payload: RTC, 32 MiB of flash differences and a checkpoint.
    private const int MaximumPayload = 64 * 1024 * 1024;
    private static ReadOnlySpan<byte> Magic => "GPLSAVE\0"u8;

    /// <summary>Whether a file is a version 1 container.</summary>
    public static bool Matches(string path)
    {
        using FileStream input = File.OpenRead(path);
        Span<byte> header = stackalloc byte[VersionOffset + sizeof(int)];
        return input.Read(header) == header.Length && header[..VersionOffset].SequenceEqual(Magic)
            && BinaryPrimitives.ReadInt32LittleEndian(header[VersionOffset..]) == 1;
    }

    /// <summary>
    /// Write a version 2 container with the same contents. The result is
    /// checked by loading it with the game it belongs to before it appears
    /// at <paramref name="outputPath"/>, which must not exist.
    /// </summary>
    public static void Convert(string gamePath, string sourcePath, string outputPath)
    {
        string source = Path.GetFullPath(sourcePath);
        string destination = Path.GetFullPath(outputPath);
        if (string.Equals(source, destination, OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        {
            throw new ArgumentException("Migration output must be separate from the source save.");
        }
        if (File.Exists(destination) || Directory.Exists(destination))
        {
            throw new IOException("Migration output already exists. Choose a new destination.");
        }

        byte[] file = File.ReadAllBytes(source);
        if (file.Length < HeaderSize + DigestSize || !CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(file.AsSpan(0, file.Length - DigestSize)), file.AsSpan(file.Length - DigestSize)))
        {
            throw new InvalidDataException("Save container checksum failed.");
        }
        int payloadLength = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(PayloadLengthOffset));
        if (payloadLength < 0 || payloadLength > MaximumPayload)
        {
            throw new InvalidDataException("Invalid save container metadata.");
        }
        var payload = new byte[payloadLength];
        using (var compressed = new MemoryStream(file, HeaderSize, file.Length - HeaderSize - DigestSize))
        using (var decoder = new BrotliStream(compressed, CompressionMode.Decompress))
        {
            decoder.ReadExactly(payload);
            if (decoder.ReadByte() != -1)
            {
                throw new InvalidDataException("Save expands beyond its declared length.");
            }
        }

        using var converted = new MemoryStream();
        converted.Write(file.AsSpan(0, HeaderSize));
        using (var encoder = new DeflateStream(converted, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            encoder.Write(payload);
        }
        byte[] bytes = converted.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(VersionOffset), CurrentVersion);
        byte[] container = [.. bytes, .. SHA256.HashData(bytes)];

        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllBytes(temporary, container);
        try
        {
            // Checks the ROM fingerprint, metadata and contents as the emulator will.
            PersistentSession.LoadIndependent(gamePath, temporary);
            File.Move(temporary, destination, overwrite: false);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }
}
