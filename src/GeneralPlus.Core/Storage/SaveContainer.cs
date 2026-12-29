// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.External;

namespace GeneralPlus.Core.Storage;

/// <summary>
/// The compact <c>.sav</c> container, version 2 (docs/SAVE_FORMAT.md), with a
/// Deflate-compressed payload. Earlier formats are converted by the migration
/// tool, not read here.
/// </summary>
internal static class SaveContainer
{
    private const int Version = 3;
    // Release 3.4.0 and earlier: without the boot identity at the end of the header.
    private const int ReleasedVersion = 2;
    private const int ReleasedHeaderSize = 72;
    private const int SectorSize = 4096;
    internal const int HeaderSize = 80;
    private const int DigestSize = 32;
    private const int RtcSize = 264;
    private const int CompressionSlice = 16 * 1024;
    /// <summary>Where the header holds the SHA-256 of the ROM file.</summary>
    internal const int SourceHashOffset = 40;
    /// <summary>Where the header holds the identity of the BIOS.</summary>
    internal const int BootIdentityOffset = 72;

    /// <summary>The most bytes a save of the largest flash can have.</summary>
    internal static int MaximumSize => MaximumLength(SpiFlash.MaximumCapacity);

    internal static ReadOnlySpan<byte> Magic => "GPLSAVE\0"u8;

    /// <summary>Encodes a complete container at once.</summary>
    public static byte[] Encode(byte[] original, ReadOnlySpan<byte> flash,
        ReadOnlySpan<byte> rtc, byte[] checkpoint, long? hostSeconds, byte[] sourceHash, ulong bootIdentity)
    {
        return new SaveCapture(Capture(original, flash, rtc, checkpoint, false, hostSeconds, sourceHash, bootIdentity)).Finish();
    }

    /// <summary>Copies the changed flash sectors and returns the steps that encode a container from them.</summary>
    /// <param name="original">The unchanged image, which must not change while encoding.</param>
    /// <param name="flash">Current flash contents.</param>
    /// <param name="rtc">Real-time clock state.</param>
    /// <param name="checkpoint">A checkpoint, or nothing.</param>
    /// <param name="hashCheckpoint">Whether the checkpoint still lacks its hashes; the steps then set them.</param>
    /// <param name="hostSeconds">Host time in Unix seconds, if known.</param>
    /// <param name="sourceHash">SHA-256 of the image as supplied.</param>
    /// <param name="bootIdentity">The <see cref="SaveOwner.BootIdentity"/> of the BIOS the session was started from.</param>
    public static IEnumerable<byte[]?> Capture(byte[] original, ReadOnlySpan<byte> flash,
        ReadOnlySpan<byte> rtc, byte[] checkpoint, bool hashCheckpoint, long? hostSeconds, byte[] sourceHash, ulong bootIdentity)
    {
        if (flash.Length != original.Length || !SpiFlash.IsSupportedCapacity(original.Length)
            || rtc.Length != RtcSize || checkpoint.Length > Gpl951xx.MaximumCheckpointSize || hostSeconds < 0
            || sourceHash.Length != DigestSize)
        {
            throw new InvalidDataException("Invalid save contents.");
        }

        using var payload = new MemoryStream();
        using var records = new BinaryWriter(payload);
        records.Write(rtc);
        var sectors = new List<int>();
        var delta = new byte[SectorSize];
        for (int offset = 0; offset < original.Length; offset += SectorSize)
        {
            ReadOnlySpan<byte> source = original.AsSpan(offset, SectorSize);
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
            sectors.Add(offset / SectorSize);
        }
        records.Flush();

        using var header = new MemoryStream();
        using var writer = new BinaryWriter(header);
        writer.Write(Magic);
        writer.Write(Version);
        writer.Write(original.Length);
        writer.Write(SectorSize);
        writer.Write(sectors.Count);
        writer.Write(hostSeconds ?? -1);
        writer.Write(checkpoint.Length);
        writer.Write(checked((int)payload.Length + checkpoint.Length));
        writer.Write(sourceHash);
        writer.Write(bootIdentity);
        writer.Flush();
        return Encode(header.ToArray(), original, sectors, payload.ToArray(), checkpoint, hashCheckpoint);
    }

    private static IEnumerable<byte[]?> Encode(byte[] header, byte[] original, List<int> sectors, byte[] records,
        byte[] checkpoint, bool hashCheckpoint)
    {
        if (hashCheckpoint)
        {
            foreach (byte[]? step in HashFlash(original, sectors, records, checkpoint).Concat(CheckpointFile.HashState(checkpoint)))
            {
                yield return step;
            }
        }
        foreach (byte[]? step in ContainerCompression.Encode(header, [records, checkpoint], CompressionLevel.Optimal, CompressionSlice))
        {
            yield return step;
        }
    }

    /// <summary>Binds a checkpoint to the captured flash contents: the original with the recorded sectors changed.</summary>
    private static IEnumerable<byte[]?> HashFlash(byte[] original, List<int> sectors, byte[] records, byte[] checkpoint)
    {
        ulong hash = PersistenceHash.Initial;
        var changed = new byte[SectorSize];
        int next = 0;
        for (int sector = 0; sector < original.Length / SectorSize; sector++)
        {
            ReadOnlySpan<byte> contents = original.AsSpan(sector * SectorSize, SectorSize);
            if (next < sectors.Count && sectors[next] == sector)
            {
                ReadOnlySpan<byte> delta = records.AsSpan(RtcSize + (next * (sizeof(int) + SectorSize)) + sizeof(int), SectorSize);
                for (int index = 0; index < SectorSize; index++)
                {
                    changed[index] = (byte)(contents[index] ^ delta[index]);
                }
                contents = changed;
                next++;
            }
            hash = PersistenceHash.Compute(contents, hash);
            if ((sector + 1) * SectorSize % PersistenceHash.SliceSize == 0)
            {
                yield return null;
            }
        }
        CheckpointFile.SetStorage(checkpoint, hash);
    }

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
        bool known = reader.ReadBytes(8).AsSpan().SequenceEqual(Magic);
        int version = reader.ReadInt32();
        if (!known || version is not (Version or ReleasedVersion))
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
            || payloadLength != RtcSize + (sectorCount * (SectorSize + sizeof(int))) + checkpointLength)
        {
            throw new InvalidDataException("Invalid save container metadata.");
        }

        int headerSize = version == ReleasedVersion ? ReleasedHeaderSize : HeaderSize;
        var payload = new byte[payloadLength];
        using (var compressedInput = new MemoryStream(file, headerSize, file.Length - headerSize - DigestSize))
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
                flash[(sector * SectorSize) + index] ^= delta[index];
            }
        }
        return new SaveContents(flash, rtc, decoded.ReadBytes(checkpointLength), hostSeconds == -1 ? null : hostSeconds);
    }

    /// <summary>Whether a container of this length could hold a save for a flash image of this size.</summary>
    /// <summary>Whether a file's header is one of these containers' and says which BIOS the session was started from.</summary>
    internal static bool HoldsBootIdentity(ReadOnlySpan<byte> header)
    {
        return header.StartsWith(Magic) && BinaryPrimitives.ReadInt32LittleEndian(header[8..]) > ReleasedVersion;
    }

    private static bool IsPlausibleLength(long length, int originalLength)
    {
        return length >= ReleasedHeaderSize + DigestSize && length <= MaximumLength(originalLength);
    }

    private static int MaximumLength(int originalLength)
    {
        int maximumPayload = RtcSize + originalLength + (originalLength / SectorSize * sizeof(int))
            + Gpl951xx.MaximumCheckpointSize;
        return HeaderSize + maximumPayload + 65536 + DigestSize;
    }
}
