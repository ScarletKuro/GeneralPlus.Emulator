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

    /// <summary>
    /// Whether a file is a save of the game whose ROM file has this SHA-256, started this way; reads
    /// only its header. A save of release 3.4.0 or earlier does not say how it was started, and
    /// counts as one without a BIOS.
    /// </summary>
    /// <param name="path">The file to look at.</param>
    /// <param name="sourceHash">SHA-256 of the ROM file as supplied.</param>
    /// <param name="bootIdentity">The <see cref="BootIdentity"/> of the BIOS the game starts from.</param>
    public static bool Matches(string path, ReadOnlySpan<byte> sourceHash, ulong bootIdentity)
    {
        Span<byte> header = stackalloc byte[SaveContainer.HeaderSize];
        using FileStream file = File.OpenRead(path);
        if (file.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) < header.Length)
        {
            return false;
        }
        int offset = header.StartsWith(SaveContainer.Magic) ? SaveContainer.SourceHashOffset
            : header.StartsWith(Gpl162xxSession.Magic) ? Gpl162xxSession.SourceHashOffset
            : -1;
        return offset >= 0 && header.Slice(offset, SHA256.HashSizeInBytes).SequenceEqual(sourceHash)
            && StoredBootIdentity(header) == bootIdentity;
    }

    private static ulong StoredBootIdentity(ReadOnlySpan<byte> header)
    {
        return SaveContainer.HoldsBootIdentity(header)
            ? BinaryPrimitives.ReadUInt64LittleEndian(header[SaveContainer.BootIdentityOffset..])
            : 0;
    }
}
