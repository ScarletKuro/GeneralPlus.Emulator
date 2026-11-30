// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of session_hash in src/session.hpp.
namespace GeneralPlus.Core.Storage;

public static class PersistenceHash
{
    public const ulong Initial = 14695981039346656037UL;

    public static ulong Compute(ReadOnlySpan<byte> bytes, ulong hash = Initial)
    {
        foreach (byte value in bytes)
        {
            hash = unchecked((hash ^ value) * 1099511628211UL);
        }
        return hash;
    }
}
