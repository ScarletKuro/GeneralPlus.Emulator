// SPDX-License-Identifier: GPL-2.0-or-later
using System.Numerics;

namespace GeneralPlus.Devices.Cards;

/// <summary>Encrypts single AES-128 blocks; the framework's AES is not available in browsers.</summary>
internal static class AesBlock
{
    /// <summary>Bytes in a block, and in a key.</summary>
    public const int Size = 16;

    private const int Rounds = 10;
    private static readonly byte[] Substitution = CreateSubstitution();

    /// <summary>Encrypts one block.</summary>
    public static byte[] Encrypt(ReadOnlySpan<byte> key, ReadOnlySpan<byte> block)
    {
        byte[] roundKey = key.ToArray();
        byte[] state = block.ToArray();
        Add(state, roundKey);
        byte constant = 1;
        for (int round = 1; round <= Rounds; round++)
        {
            state = SubstituteAndShift(state);
            if (round < Rounds)
            {
                MixColumns(state);
            }
            NextRoundKey(roundKey, constant);
            constant = Double(constant);
            Add(state, roundKey);
        }
        return state;
    }

    private static void Add(byte[] state, byte[] roundKey)
    {
        for (int index = 0; index < Size; index++)
        {
            state[index] ^= roundKey[index];
        }
    }

    // Columns are stored one after another; row r moves r columns to the left.
    private static byte[] SubstituteAndShift(byte[] state)
    {
        var result = new byte[Size];
        for (int index = 0; index < Size; index++)
        {
            result[index] = Substitution[state[(index + (index % 4 * 4)) % Size]];
        }
        return result;
    }

    private static void MixColumns(byte[] state)
    {
        for (int column = 0; column < Size; column += 4)
        {
            byte first = state[column];
            byte all = (byte)(state[column] ^ state[column + 1] ^ state[column + 2] ^ state[column + 3]);
            for (int row = 0; row < 4; row++)
            {
                byte next = row == 3 ? first : state[column + row + 1];
                state[column + row] ^= (byte)(all ^ Double((byte)(state[column + row] ^ next)));
            }
        }
    }

    private static void NextRoundKey(byte[] key, byte constant)
    {
        key[0] ^= (byte)(Substitution[key[13]] ^ constant);
        key[1] ^= Substitution[key[14]];
        key[2] ^= Substitution[key[15]];
        key[3] ^= Substitution[key[12]];
        for (int index = 4; index < Size; index++)
        {
            key[index] ^= key[index - 4];
        }
    }

    // Doubles in the field of the AES polynomial.
    private static byte Double(byte value)
    {
        return (byte)((value << 1) ^ ((value >> 7) * 0x1b));
    }

    // Steps through a generator's powers and its inverse's together, so each pair is reciprocal.
    private static byte[] CreateSubstitution()
    {
        var table = new byte[256];
        byte value = 1;
        byte inverse = 1;
        do
        {
            value ^= Double(value);
            inverse ^= (byte)(inverse << 1);
            inverse ^= (byte)(inverse << 2);
            inverse ^= (byte)(inverse << 4);
            inverse ^= (byte)((inverse >> 7) * 0x09);
            table[value] = (byte)(inverse ^ BitOperations.RotateLeft((uint)(inverse * 0x01010101), 1)
                ^ BitOperations.RotateLeft((uint)(inverse * 0x01010101), 2)
                ^ BitOperations.RotateLeft((uint)(inverse * 0x01010101), 3)
                ^ BitOperations.RotateLeft((uint)(inverse * 0x01010101), 4) ^ 0x63);
        }
        while (value != 1);
        table[0] = 0x63;
        return table;
    }
}
