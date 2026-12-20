// SPDX-License-Identifier: GPL-2.0-or-later
using System.IO.Compression;
using System.Security.Cryptography;
using GeneralPlus.Core.Chips.Gpl951xx;
using GeneralPlus.Core.External;

namespace GeneralPlus.Core.Storage;

/// <summary>
/// The compact <c>.sav</c> container, version 2 (docs/SAVE_FORMAT.md), with a
/// Deflate-compressed payload. Earlier formats are converted by the migration
/// tool, not read here.
/// </summary>
internal static class SaveContainer
{
    private const int Version = 2;
    private const int SectorSize = 4096;
    private const int HeaderSize = 72;
    private const int DigestSize = 32;
    private const int RtcSize = 264;
    private static ReadOnlySpan<byte> Magic => "GPLSAVE\0"u8;

    /// <summary>Whether a file starts like a container of any version.</summary>
    public static bool IsContainer(string path)
    {
        using var input = File.OpenRead(path);
        Span<byte> header = stackalloc byte[8];
        return input.Read(header) == header.Length && header.SequenceEqual(Magic);
    }

    public static byte[] Encode(ReadOnlySpan<byte> original, ReadOnlySpan<byte> flash,
        ReadOnlySpan<byte> rtc, ReadOnlySpan<byte> checkpoint, long? hostSeconds, ReadOnlySpan<byte> sourceHash = default)
    {
        if (flash.Length != original.Length || !SpiFlash.IsSupportedCapacity(original.Length)
            || rtc.Length != RtcSize || checkpoint.Length > Gpl951xx.MaximumCheckpointSize || hostSeconds < 0
            || (!sourceHash.IsEmpty && sourceHash.Length != DigestSize))
        {
            throw new InvalidDataException("Invalid save contents.");
        }

        using var payload = new MemoryStream();
        using var records = new BinaryWriter(payload);
        records.Write(rtc);
        int sectors = 0;
        var delta = new byte[SectorSize];
        for (int offset = 0; offset < original.Length; offset += SectorSize)
        {
            ReadOnlySpan<byte> source = original.Slice(offset, SectorSize);
            ReadOnlySpan<byte> current = flash.Slice(offset, SectorSize);
            if (source.SequenceEqual(current))
            {
                continue;
            }
            records.Write(offset / SectorSize);
            for (int index = 0; index < SectorSize; index++)
            {
                delta[index] = (byte)(source[index] ^ current[index]);
            }
            records.Write(delta);
            sectors++;
        }
        records.Write(checkpoint);
        records.Flush();

        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        writer.Write(Magic);
        writer.Write(Version);
        writer.Write(original.Length);
        writer.Write(SectorSize);
        writer.Write(sectors);
        writer.Write(hostSeconds ?? -1);
        writer.Write(checkpoint.Length);
        writer.Write(checked((int)payload.Length));
        writer.Write(sourceHash.IsEmpty ? SHA256.HashData(original) : sourceHash);
        writer.Flush();
        using (var compressed = new DeflateStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            payload.Position = 0;
            payload.CopyTo(compressed);
        }
        byte[] digest = SHA256.HashData(output.GetBuffer().AsSpan(0, checked((int)output.Length)));
        writer.Write(digest);
        return output.ToArray();
    }

    /// <summary>Reads a container file, refusing an implausible size before reading it.</summary>
    public static SaveContents Read(string path, ReadOnlySpan<byte> original, ReadOnlySpan<byte> sourceHash = default)
    {
        long length = new FileInfo(path).Length;
        if (!IsPlausibleLength(length, original.Length))
        {
            throw new InvalidDataException("Invalid save container length.");
        }
        byte[] file = File.ReadAllBytes(path);
        if (file.Length != length)
        {
            throw new InvalidDataException("Save container changed while reading.");
        }
        return Read(file, original, sourceHash);
    }

    /// <summary>Reads a container held in memory.</summary>
    /// <param name="file">The container bytes.</param>
    /// <param name="original">The decoded flash image of the game the save belongs to.</param>
    /// <param name="sourceHash">SHA-256 of the ROM file as supplied; empty to hash <paramref name="original"/>.</param>
    public static SaveContents Read(byte[] file, ReadOnlySpan<byte> original, ReadOnlySpan<byte> sourceHash = default)
    {
        if (!IsPlausibleLength(file.Length, original.Length))
        {
            throw new InvalidDataException("Invalid save container length.");
        }
        if (!CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(file.AsSpan(0, file.Length - DigestSize)), file.AsSpan(file.Length - DigestSize)))
        {
            throw new InvalidDataException("Save container checksum failed.");
        }
        using var input = new MemoryStream(file, writable: false);
        using var reader = new BinaryReader(input);
        if (!reader.ReadBytes(8).AsSpan().SequenceEqual(Magic) || reader.ReadInt32() != Version)
        {
            throw new InvalidDataException("Unsupported save container version.");
        }
        int romLength = reader.ReadInt32();
        int sectorSize = reader.ReadInt32();
        int sectorCount = reader.ReadInt32();
        long hostSeconds = reader.ReadInt64();
        int checkpointLength = reader.ReadInt32();
        int payloadLength = reader.ReadInt32();
        byte[] romHash = reader.ReadBytes(DigestSize);
        ReadOnlySpan<byte> expectedHash = sourceHash.IsEmpty ? SHA256.HashData(original) : sourceHash;
        if (romLength != original.Length || !CryptographicOperations.FixedTimeEquals(expectedHash, romHash))
        {
            throw new InvalidDataException("Save does not match the original ROM. Supply the ROM used to create it.");
        }
        if (sectorSize != SectorSize || sectorCount < 0 || sectorCount > original.Length / SectorSize
            || hostSeconds < -1 || checkpointLength < 0 || checkpointLength > Gpl951xx.MaximumCheckpointSize
            || payloadLength != RtcSize + sectorCount * (SectorSize + sizeof(int)) + checkpointLength)
        {
            throw new InvalidDataException("Invalid save container metadata.");
        }

        var payload = new byte[payloadLength];
        using (var compressedInput = new MemoryStream(file, HeaderSize, file.Length - HeaderSize - DigestSize))
        using (var decompressor = new DeflateStream(compressedInput, CompressionMode.Decompress))
        {
            decompressor.ReadExactly(payload);
            if (decompressor.ReadByte() != -1)
            {
                throw new InvalidDataException("Save expands beyond its declared length.");
            }
        }
        using var decoded = new BinaryReader(new MemoryStream(payload, writable: false));
        byte[] rtc = decoded.ReadBytes(RtcSize);
        byte[] flash = original.ToArray();
        int previous = -1;
        for (int record = 0; record < sectorCount; record++)
        {
            int sector = decoded.ReadInt32();
            if (sector <= previous || sector >= original.Length / SectorSize)
            {
                throw new InvalidDataException("Save sector indices must be unique, ordered and within the flash image.");
            }
            previous = sector;
            byte[] delta = decoded.ReadBytes(SectorSize);
            if (delta.AsSpan().IndexOfAnyExcept((byte)0) < 0)
            {
                throw new InvalidDataException("Save contains an unchanged flash sector.");
            }
            for (int index = 0; index < SectorSize; index++)
            {
                flash[sector * SectorSize + index] ^= delta[index];
            }
        }
        return new SaveContents(flash, rtc, decoded.ReadBytes(checkpointLength), hostSeconds == -1 ? null : hostSeconds);
    }

    /// <summary>Whether a container of this length could hold a save for a flash image of this size.</summary>
    private static bool IsPlausibleLength(long length, int originalLength)
    {
        int maximumPayload = RtcSize + originalLength + originalLength / SectorSize * sizeof(int)
            + Gpl951xx.MaximumCheckpointSize;
        return length >= HeaderSize + DigestSize && length <= HeaderSize + maximumPayload + 65536 + DigestSize;
    }
}
