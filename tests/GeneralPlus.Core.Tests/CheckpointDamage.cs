// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl951xx;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Tests;

/// <summary>Checkpoints a restore rejects only after reading the whole state.</summary>
internal static class CheckpointDamage
{
    /// <summary>The checkpoint with one byte too many, its length and checksum updated.</summary>
    public static byte[] Overlong(byte[] checkpoint)
    {
        byte[] damaged = [.. checkpoint, 0];
        BinaryPrimitives.WriteUInt64LittleEndian(damaged.AsSpan(28), (ulong)(damaged.Length - Gpl951xx.CheckpointHeaderSize));
        BinaryPrimitives.WriteUInt64LittleEndian(damaged.AsSpan(36),
            PersistenceHash.Compute(damaged.AsSpan(Gpl951xx.CheckpointHeaderSize)));
        return damaged;
    }
}
