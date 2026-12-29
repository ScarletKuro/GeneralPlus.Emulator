// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Numerics;

namespace GeneralPlus.Devices;

/// <summary>Fixed-length legacy header integrity check, available without browser crypto MD5.</summary>
internal static class CardHeaderChecksum
{
    private static ReadOnlySpan<uint> Constants =>
    [
        0xd76aa478, 0xe8c7b756, 0x242070db, 0xc1bdceee, 0xf57c0faf, 0x4787c62a, 0xa8304613, 0xfd469501,
        0x698098d8, 0x8b44f7af, 0xffff5bb1, 0x895cd7be, 0x6b901122, 0xfd987193, 0xa679438e, 0x49b40821,
        0xf61e2562, 0xc040b340, 0x265e5a51, 0xe9b6c7aa, 0xd62f105d, 0x02441453, 0xd8a1e681, 0xe7d3fbc8,
        0x21e1cde6, 0xc33707d6, 0xf4d50d87, 0x455a14ed, 0xa9e3e905, 0xfcefa3f8, 0x676f02d9, 0x8d2a4c8a,
        0xfffa3942, 0x8771f681, 0x6d9d6122, 0xfde5380c, 0xa4beea44, 0x4bdecfa9, 0xf6bb4b60, 0xbebfbc70,
        0x289b7ec6, 0xeaa127fa, 0xd4ef3085, 0x04881d05, 0xd9d4d039, 0xe6db99e5, 0x1fa27cf8, 0xc4ac5665,
        0xf4292244, 0x432aff97, 0xab9423a7, 0xfc93a039, 0x655b59c3, 0x8f0ccc92, 0xffeff47d, 0x85845dd1,
        0x6fa87e4f, 0xfe2ce6e0, 0xa3014314, 0x4e0811a1, 0xf7537e82, 0xbd3af235, 0x2ad7d2bb, 0xeb86d391
    ];
    private static ReadOnlySpan<int> Shifts => [7, 12, 17, 22, 5, 9, 14, 20, 4, 11, 16, 23, 6, 10, 15, 21];

    public static byte[] Compute(ReadOnlySpan<byte> header)
    {
        if (header.Length != 64)
        {
            throw new ArgumentException("Supply exactly 64 header bytes.", nameof(header));
        }
        Span<byte> padded = stackalloc byte[128];
        padded.Clear();
        header.CopyTo(padded);
        padded[64] = 0x80;
        BinaryPrimitives.WriteUInt64LittleEndian(padded[120..], 512);
        uint h0 = 0x67452301, h1 = 0xefcdab89, h2 = 0x98badcfe, h3 = 0x10325476;
        for (int block = 0; block < 128; block += 64)
        {
            uint a = h0, b = h1, c = h2, d = h3;
            for (int i = 0; i < 64; i++)
            {
                uint mix;
                int word;
                if (i < 16)
                {
                    mix = (b & c) | (~b & d);
                    word = i;
                }
                else if (i < 32)
                {
                    mix = (d & b) | (~d & c);
                    word = ((5 * i) + 1) & 15;
                }
                else if (i < 48)
                {
                    mix = b ^ c ^ d;
                    word = ((3 * i) + 5) & 15;
                }
                else
                {
                    mix = c ^ (b | ~d);
                    word = (7 * i) & 15;
                }
                uint next = unchecked(b + BitOperations.RotateLeft(unchecked(a + mix + Constants[i]
                    + BinaryPrimitives.ReadUInt32LittleEndian(padded[(block + (word * 4))..])), Shifts[(i / 16 * 4) + (i & 3)]));
                a = d;
                d = c;
                c = b;
                b = next;
            }
            h0 = unchecked(h0 + a);
            h1 = unchecked(h1 + b);
            h2 = unchecked(h2 + c);
            h3 = unchecked(h3 + d);
        }
        var digest = new byte[16];
        BinaryPrimitives.WriteUInt32LittleEndian(digest, h0);
        BinaryPrimitives.WriteUInt32LittleEndian(digest.AsSpan(4), h1);
        BinaryPrimitives.WriteUInt32LittleEndian(digest.AsSpan(8), h2);
        BinaryPrimitives.WriteUInt32LittleEndian(digest.AsSpan(12), h3);
        return digest;
    }
}
