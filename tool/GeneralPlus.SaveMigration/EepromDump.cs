// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

namespace GeneralPlus.SaveMigration;

/// <summary>
/// A raw dump of the serial EEPROM beside a NAND cartridge. The emulator
/// reads only its own save container (docs/SAVE_FORMAT.md), which also names
/// the cartridge the contents belong to.
/// </summary>
public static class EepromDump
{
    /// <summary>
    /// Writes a NAND save container with the dump's contents to
    /// <paramref name="outputPath"/>, which must not exist.
    /// </summary>
    /// <exception cref="InvalidDataException">The dump is not 1 KiB.</exception>
    public static void Convert(string gamePath, string sourcePath, string outputPath)
    {
        string destination = MigrationOutput.Validate(outputPath, Path.GetFullPath(sourcePath));
        byte[] container = Gpl162xxSession.CreateSave(File.ReadAllBytes(gamePath), File.ReadAllBytes(sourcePath));
        MigrationOutput.Write(destination, container);
    }
}
