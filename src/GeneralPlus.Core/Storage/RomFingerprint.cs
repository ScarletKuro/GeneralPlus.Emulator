// SPDX-License-Identifier: GPL-2.0-or-later
using System.Security.Cryptography;

namespace GeneralPlus.Core.Storage;

/// <summary>
/// The hashes of a complete ROM file, as supplied: profiles list the first and saves name the
/// second.
/// </summary>
/// <param name="Sha1">SHA1 in upper-case hexadecimal.</param>
/// <param name="Sha256">SHA-256 in upper-case hexadecimal.</param>
public sealed record RomFingerprint(string Sha1, string Sha256)
{
    /// <summary>Hashes a ROM file's contents.</summary>
    public static RomFingerprint Of(ReadOnlySpan<byte> rom)
    {
        return new RomFingerprint(Convert.ToHexString(SHA1.HashData(rom)), Convert.ToHexString(SHA256.HashData(rom)));
    }

    /// <summary>The SHA-256 as saves store it.</summary>
    public byte[] Sha256Bytes() => Convert.FromHexString(Sha256);
}
