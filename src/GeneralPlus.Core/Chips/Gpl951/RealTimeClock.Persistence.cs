// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of Machine::session_state and rtc_snapshot in src/machine.cpp.
using System.Buffers.Binary;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl951;

public sealed partial class RealTimeClock
{
    /// <summary>
    /// The battery-backed state kept with save data: the 256 register bytes
    /// followed by the counter as a little-endian 64-bit value.
    /// </summary>
    public byte[] ExportPersistentState()
    {
        var data = new byte[264];
        Registers.CopyTo(data, 0);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(256), Ticks);
        return data;
    }

    internal void ImportPersistentState(ReadOnlySpan<byte> data)
    {
        if (data.Length != 264)
        {
            throw new InvalidDataException("RTC data must contain exactly 264 bytes.");
        }
        data[..256].CopyTo(Registers);
        // Released versions counted on past the last value.
        Ticks = BinaryPrimitives.ReadUInt64LittleEndian(data[256..]) & MaximumCounter;
    }

    internal void ArchiveCounters(SessionArchive archive)
    {
        Ticks = archive.U64(Ticks) & MaximumCounter;
        CycleRemainder = archive.U64(CycleRemainder);
    }
}
