// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Storage;
using GeneralPlus.SaveMigration;

namespace GeneralPlus.Testing;

/// <summary>
/// The C++ reference's save layout: full flash plus RTC, clock and resume
/// sidecars. The emulator reads only its own container, so tests write this
/// layout for the reference and import it through the migration tool.
/// </summary>
internal static class LegacySaveFixture
{
    /// <summary>
    /// Convert legacy files at <paramref name="path"/> into a container beside
    /// them and return its path, as a user would with the migration tool.
    /// </summary>
    public static string Import(string? bootPath, string gamePath, string path, string suffix = ".container")
    {
        string container = path + suffix;
        if (File.Exists(container))
        {
            File.Delete(container);
        }
        LegacySaveMigration.Migrate(gamePath, path, container, bootPath);
        return container;
    }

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
