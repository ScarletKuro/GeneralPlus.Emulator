// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Security.Cryptography;

namespace GeneralPlus.Core.Storage;

/// <summary>Tells which game a save container belongs to and what it was started from, whatever the file is called.</summary>
public static class SaveOwner
{
    /// <summary>Identifies the BIOS a game starts from: a hash of its image, or 0 without one.</summary>
    public static ulong BootIdentity(ReadOnlySpan<byte> bootRom)
    {
        return bootRom.IsEmpty ? 0 : PersistenceHash.Compute(bootRom);
    }

    /// <summary>Whether a file is a save of the game whose ROM file has this SHA-256; reads only its header.</summary>
    /// <param name="path">The file to look at.</param>
    /// <param name="sourceHash">SHA-256 of the ROM file as supplied.</param>
    public static bool Matches(string path, ReadOnlySpan<byte> sourceHash)
    {
        Span<byte> header = stackalloc byte[SaveContainer.HeaderSize];
        if (!TryReadHeader(path, header))
        {
            return false;
        }
        int offset = header.StartsWith(SaveContainer.Magic) ? SaveContainer.SourceHashOffset
            : header.StartsWith(Gpl162xxSession.Magic) ? Gpl162xxSession.SourceHashOffset
            : -1;
        return offset >= 0 && header.Slice(offset, SHA256.HashSizeInBytes).SequenceEqual(sourceHash);
    }

    /// <summary>
    /// The <see cref="BootIdentity"/> a save that <see cref="Matches"/> the game was started from, or
    /// null when nothing in it depends on that: it then continues whichever way the game starts.
    /// </summary>
    /// <remarks>
    /// The header of a save of release 3.4.0 or earlier does not say, so its checkpoint is decoded
    /// for the BIOS it holds.
    /// </remarks>
    /// <param name="path">The save.</param>
    /// <param name="rom">The ROM file's contents.</param>
    public static ulong? StoredBootIdentity(string path, byte[] rom)
    {
        Span<byte> header = stackalloc byte[SaveContainer.HeaderSize];
        if (!TryReadHeader(path, header) || !header.StartsWith(SaveContainer.Magic))
        {
            return null;
        }
        return SaveContainer.HoldsBootIdentity(header)
            ? BinaryPrimitives.ReadUInt64LittleEndian(header[SaveContainer.BootIdentityOffset..])
            : SpiSession.CheckpointBootIdentity(rom, File.ReadAllBytes(path));
    }

    private static bool TryReadHeader(string path, Span<byte> header)
    {
        using FileStream file = File.OpenRead(path);
        return file.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) == header.Length;
    }
}
