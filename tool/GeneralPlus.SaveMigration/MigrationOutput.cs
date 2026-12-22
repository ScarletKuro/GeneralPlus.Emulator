// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

namespace GeneralPlus.SaveMigration;

/// <summary>The file a migration creates.</summary>
internal static class MigrationOutput
{
    /// <summary>
    /// The full path of the output, after checking that writing it replaces nothing.
    /// </summary>
    /// <param name="outputPath">Where the converted save goes.</param>
    /// <param name="sources">Full paths of the files being converted.</param>
    /// <exception cref="ArgumentException">The output is one of the sources.</exception>
    /// <exception cref="IOException">The output already exists.</exception>
    public static string Validate(string outputPath, params ReadOnlySpan<string> sources)
    {
        string destination = Path.GetFullPath(outputPath);
        StringComparison comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        foreach (string source in sources)
        {
            if (string.Equals(destination, source, comparison))
            {
                throw new ArgumentException("Migration output must be separate from the source save files.");
            }
        }
        if (File.Exists(destination) || Directory.Exists(destination))
        {
            throw new IOException("Migration output already exists. Choose a new destination.");
        }
        return destination;
    }

    /// <summary>Writes the finished save, creating its directory if needed; an existing file is never replaced.</summary>
    public static void Write(string destination, byte[] container)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        AtomicFile.Write(destination, container, overwrite: false);
    }
}
