// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Storage;

/// <summary>Converts legacy flash and optional RTC/clock/resume sidecars without changing the source files.</summary>
public static class LegacySaveMigration
{
    /// <summary>Writes a new compact save container from a legacy flash save and its <c>.rtc</c>, <c>.clock</c> and <c>.resume</c> sidecars.</summary>
    /// <param name="gamePath">SPI flash image the legacy save belongs to.</param>
    /// <param name="legacySavePath">Legacy flash save; sidecars are looked up next to it by suffix.</param>
    /// <param name="outputPath">Destination container; it must not exist yet.</param>
    /// <param name="bootPath">Boot ROM used by the legacy session, or <see langword="null"/> for an independent-boot session.</param>
    /// <exception cref="InvalidDataException">The sidecars are invalid or the RTC and resume checkpoint disagree.</exception>
    public static void Migrate(string gamePath, string legacySavePath, string outputPath, string? bootPath = null)
    {
        PersistentSession.MigrateLegacy(bootPath, gamePath, legacySavePath, outputPath);
    }
}
