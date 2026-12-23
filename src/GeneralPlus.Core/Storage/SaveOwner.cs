// SPDX-License-Identifier: GPL-2.0-or-later
using System.Security.Cryptography;

namespace GeneralPlus.Core.Storage;

/// <summary>Tells which game a save container belongs to from its header, whatever the file is called.</summary>
public static class SaveOwner
{
    // Both containers name the image within their first 72 bytes.
    private const int HeaderSize = 72;

    /// <summary>Whether a file is a save of the game whose ROM file has this SHA-256; reads only its header.</summary>
    /// <param name="path">The file to look at.</param>
    /// <param name="sourceHash">SHA-256 of the ROM file as supplied.</param>
    public static bool Matches(string path, ReadOnlySpan<byte> sourceHash)
    {
        Span<byte> header = stackalloc byte[HeaderSize];
        using FileStream file = File.OpenRead(path);
        if (file.ReadAtLeast(header, HeaderSize, throwOnEndOfStream: false) < HeaderSize)
        {
            return false;
        }
        int offset = header.StartsWith(SaveContainer.Magic) ? SaveContainer.SourceHashOffset
            : header.StartsWith(Gpl162xxSession.Magic) ? Gpl162xxSession.SourceHashOffset
            : -1;
        return offset >= 0 && header.Slice(offset, SHA256.HashSizeInBytes).SequenceEqual(sourceHash);
    }
}
