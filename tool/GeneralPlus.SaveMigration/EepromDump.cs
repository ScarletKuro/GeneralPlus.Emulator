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
        string destination = Path.GetFullPath(outputPath);
        if (File.Exists(destination) || Directory.Exists(destination))
        {
            throw new IOException("Migration output already exists. Choose a new destination.");
        }
        byte[] container = NandSession.CreateSave(File.ReadAllBytes(gamePath), File.ReadAllBytes(sourcePath));

        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        string temporary = $"{destination}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllBytes(temporary, container);
            File.Move(temporary, destination, overwrite: false);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }
}
