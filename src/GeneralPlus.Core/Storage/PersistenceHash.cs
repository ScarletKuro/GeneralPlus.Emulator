// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of session_hash in src/session.hpp.
namespace GeneralPlus.Core.Storage;

/// <summary>64-bit FNV-1a hash used to check save payloads and link stored host timestamps to RTC state.</summary>
public static class PersistenceHash
{
    /// <summary>Bytes hashed in one step while a save is encoded alongside the running game.</summary>
    internal const int SliceSize = 256 * 1024;

    /// <summary>FNV-1a 64-bit offset basis, the hash of an empty input.</summary>
    public const ulong Initial = 14695981039346656037UL;

    /// <summary>Folds <paramref name="bytes"/> into a running FNV-1a hash.</summary>
    /// <param name="bytes">Data to hash.</param>
    /// <param name="hash">Hash to continue from; <see cref="Initial"/> starts a new one.</param>
    /// <returns>The updated hash.</returns>
    public static ulong Compute(ReadOnlySpan<byte> bytes, ulong hash = Initial)
    {
        foreach (byte value in bytes)
        {
            hash = unchecked((hash ^ value) * 1099511628211UL);
        }
        return hash;
    }
}
