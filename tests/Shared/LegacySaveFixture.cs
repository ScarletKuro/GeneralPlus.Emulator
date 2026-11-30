// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Hardware;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Testing;

internal static class LegacySaveFixture
{
    public static void Write(Gpl951xx machine, string path, long? hostSeconds, bool checkpoint = true)
    {
        File.WriteAllBytes(path, machine.Bus.Flash.Data.ToArray());
        byte[] rtc = machine.Rtc.ExportPersistentState();
        File.WriteAllBytes(path + ".rtc", rtc);
        if (hostSeconds.HasValue)
        {
            var clock = new byte[32];
            "CHIIHOST"u8.CopyTo(clock);
            BinaryPrimitives.WriteInt64LittleEndian(clock.AsSpan(8), hostSeconds.Value);
            BinaryPrimitives.WriteUInt64LittleEndian(clock.AsSpan(16), PersistenceHash.Compute(rtc));
            BinaryPrimitives.WriteUInt64LittleEndian(clock.AsSpan(24), PersistenceHash.Compute(clock.AsSpan(0, 24)));
            File.WriteAllBytes(path + ".clock", clock);
        }
        if (checkpoint)
        {
            File.WriteAllBytes(path + ".resume", machine.CreateCheckpoint());
        }
    }
}
