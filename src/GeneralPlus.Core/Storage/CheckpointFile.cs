// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of the session file header in src/machine.cpp.
using System.Buffers.Binary;

namespace GeneralPlus.Core.Storage;

/// <summary>
/// The header every chip's checkpoint starts with: magic, layout version, the
/// ROM and persistent storage the state belongs to, payload length and payload hash.
/// </summary>
internal static class CheckpointFile
{
    /// <summary>Bytes before the payload.</summary>
    public const int HeaderSize = 44;

    /// <summary>Wraps a state payload.</summary>
    public static byte[] Create(ReadOnlySpan<byte> magic, uint version, ulong rom, ulong storage, ReadOnlySpan<byte> state)
    {
        var file = new byte[HeaderSize + state.Length];
        magic.CopyTo(file);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(8), version);
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(12), rom);
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(20), storage);
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(28), (ulong)state.Length);
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(36), PersistenceHash.Compute(state));
        state.CopyTo(file.AsSpan(HeaderSize));
        return file;
    }

    /// <summary>The layout version of a checkpoint file.</summary>
    /// <exception cref="InvalidDataException">The file is too large or not a checkpoint of this chip.</exception>
    public static uint ReadVersion(ReadOnlySpan<byte> file, ReadOnlySpan<byte> magic, int maximumSize)
    {
        if (file.Length > maximumSize)
        {
            throw new InvalidDataException("Session exceeds maximum size.");
        }
        if (file.Length < HeaderSize || !file.StartsWith(magic))
        {
            throw new InvalidDataException("Session version is incompatible.");
        }
        return BinaryPrimitives.ReadUInt32LittleEndian(file[8..]);
    }

    /// <summary>The state payload, once its version is known to be supported.</summary>
    /// <exception cref="InvalidDataException">The state is damaged or belongs to another ROM or save.</exception>
    public static ReadOnlySpan<byte> ReadState(ReadOnlySpan<byte> file, ulong rom, ulong storage)
    {
        if (BinaryPrimitives.ReadUInt64LittleEndian(file[12..]) != rom
            || BinaryPrimitives.ReadUInt64LittleEndian(file[20..]) != storage)
        {
            throw new InvalidDataException("Session does not match the ROM or flash save.");
        }
        if (BinaryPrimitives.ReadUInt64LittleEndian(file[28..]) != (ulong)(file.Length - HeaderSize))
        {
            throw new InvalidDataException("Invalid session length.");
        }
        ReadOnlySpan<byte> state = file[HeaderSize..];
        if (BinaryPrimitives.ReadUInt64LittleEndian(file[36..]) != PersistenceHash.Compute(state))
        {
            throw new InvalidDataException("Session checksum failed.");
        }
        return state;
    }
}
