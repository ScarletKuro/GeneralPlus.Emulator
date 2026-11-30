// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Storage;

/// <summary>Converts legacy flash and optional RTC/clock/resume sidecars without changing the source files.</summary>
public static class LegacySaveMigration
{
    public static void Migrate(string gamePath, string legacySavePath, string outputPath, string? bootPath = null)
    {
        PersistentSession.MigrateLegacy(bootPath, gamePath, legacySavePath, outputPath);
    }
}
