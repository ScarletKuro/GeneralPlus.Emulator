// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Security.Cryptography;
using GeneralPlus.Core.External;

namespace GeneralPlus.Devices.Cards;

/// <summary>
/// Makes the NFC cards a game accepts, from the secrets in its own ROM. A card's password, and the
/// key of the block holding its number, derive from its UID.
/// </summary>
/// <remarks>
/// Two HMAC-SHA-256 rounds with a nibble substitution between them turn the UID into 32 bytes: the
/// AES-128 key (0-15), the start of the counter (24-31) and the password (28-31). The block is
/// AES-128-CTR of the card number, three bytes the game ignores, and an 11-byte signature.
/// </remarks>
public sealed class NfcCardMaker
{
    private const int SignatureLength = 11;
    private const int KeyLength = 10;
    private const int SubstitutionLength = 16;
    // The signature, the substitution, then both keys: a line of text each, ended by a newline
    // and a zero, with a spare word between them.
    private const int SubstitutionOffset = SignatureLength;
    private const int FirstKeyOffset = SubstitutionOffset + SubstitutionLength;
    private const int SecondKeyOffset = FirstKeyOffset + KeyLength + 3;
    private const int SecretsLength = SecondKeyOffset + KeyLength + 2;
    private const int PageCount = 45;
    private const int FormatPage = 4;
    private const int SealedPage = 6;
    private readonly byte[] _signature;
    private readonly byte[] _substitution;
    private readonly byte[] _firstKey;
    private readonly byte[] _secondKey;

    private NfcCardMaker(ReadOnlySpan<byte> secrets)
    {
        _signature = secrets[..SignatureLength].ToArray();
        _substitution = secrets.Slice(SubstitutionOffset, SubstitutionLength).ToArray();
        _firstKey = secrets.Slice(FirstKeyOffset, KeyLength).ToArray();
        _secondKey = secrets.Slice(SecondKeyOffset, KeyLength).ToArray();
    }

    /// <summary>Finds the secrets in a game's flash image, or returns null without them.</summary>
    /// <param name="flash">The decoded image, in which each byte of the secrets takes a word.</param>
    public static NfcCardMaker? Find(ReadOnlySpan<byte> flash)
    {
        Span<byte> secrets = stackalloc byte[SecretsLength];
        for (int start = 0; start + (SecretsLength * sizeof(ushort)) <= flash.Length; start += sizeof(ushort))
        {
            if (TryRead(flash[start..], secrets))
            {
                return new NfcCardMaker(secrets);
            }
        }
        return null;
    }

    /// <summary>Makes the card with this number.</summary>
    public NfcTag Make(byte number)
    {
        // Any UID will do; NXP's manufacturer code comes first.
        byte[] uid = [0x04, 0, 0, 0, 0, 0, number];
        byte[] derived = Derive(uid);
        var pages = new byte[PageCount * NfcTag.PageSize];
        uid.AsSpan(0, 3).CopyTo(pages);
        pages[3] = (byte)(0x88 ^ uid[0] ^ uid[1] ^ uid[2]);
        uid.AsSpan(3).CopyTo(pages.AsSpan(4));
        pages[8] = (byte)(uid[3] ^ uid[4] ^ uid[5] ^ uid[6]);
        ReadOnlySpan<byte> format = [(byte)'B', (byte)'A', (byte)'N', (byte)'T', 0x11, 0x01, 0x00, 0x00];
        format.CopyTo(pages.AsSpan(FormatPage * NfcTag.PageSize));
        Seal(number, uid, derived).CopyTo(pages.AsSpan(SealedPage * NfcTag.PageSize));
        return new NfcTag(uid, pages, derived.AsSpan(28, 4), [0xbe, 0xef], SealedPage);
    }

    private static bool TryRead(ReadOnlySpan<byte> image, Span<byte> secrets)
    {
        int seen = 0;
        for (int index = 0; index < SecretsLength; index++)
        {
            ushort value = BinaryPrimitives.ReadUInt16LittleEndian(image[(index * sizeof(ushort))..]);
            bool substitution = index is >= SubstitutionOffset and < FirstKeyOffset;
            bool valid = substitution
                ? value < SubstitutionLength && (seen & (1 << value)) == 0
                : index switch
                {
                    FirstKeyOffset + KeyLength or SecondKeyOffset + KeyLength => value == '\n',
                    FirstKeyOffset + KeyLength + 1 or SecondKeyOffset + KeyLength + 1 => value == 0,
                    FirstKeyOffset + KeyLength + 2 => true,
                    _ => value is >= 0x20 and < 0x7f
                };
            if (!valid)
            {
                return false;
            }
            seen |= substitution ? 1 << value : 0;
            secrets[index] = (byte)value;
        }
        return true;
    }

    private byte[] Derive(ReadOnlySpan<byte> uid)
    {
        byte[] derived = HMACSHA256.HashData(_firstKey, uid);
        for (int index = 0; index < derived.Length; index++)
        {
            derived[index] = (byte)((_substitution[derived[index] >> 4] << 4) | _substitution[derived[index] & 15]);
        }
        return HMACSHA256.HashData(_secondKey, derived);
    }

    private byte[] Seal(byte number, ReadOnlySpan<byte> uid, ReadOnlySpan<byte> derived)
    {
        var counter = new byte[AesBlock.Size];
        derived.Slice(24, 8).CopyTo(counter);
        uid.CopyTo(counter.AsSpan(8));
        for (int index = 0; index < AesBlock.Size - 1; index++)
        {
            counter[index] ^= derived[index];
        }
        var block = new byte[AesBlock.Size];
        block[0] = number;
        _signature.CopyTo(block, 4);
        byte[] stream = AesBlock.Encrypt(derived[..AesBlock.Size], counter);
        for (int index = 0; index < AesBlock.Size; index++)
        {
            block[index] ^= stream[index];
        }
        return block;
    }
}
