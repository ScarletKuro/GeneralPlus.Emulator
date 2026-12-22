// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Storage;

/// <summary>Writes files so that an interrupted write never leaves a damaged one.</summary>
public static class AtomicFile
{
    /// <summary>Writes a temporary file beside the destination, flushes it to disk and moves it into place.</summary>
    /// <param name="path">Destination, in an existing directory.</param>
    /// <param name="data">Contents of the file.</param>
    /// <param name="overwrite">Whether to replace an existing file; otherwise one causes an <see cref="IOException"/>.</param>
    public static void Write(string path, ReadOnlySpan<byte> data, bool overwrite = true)
    {
        string absolute = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(absolute)!;
        string temporary = Path.Combine(directory, $".{Path.GetFileName(absolute)}.{Guid.NewGuid():N}.tmp");
        try
        {
            // CreateNew avoids truncating a stale file or following a pre-existing temp symlink.
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 65536, FileOptions.WriteThrough))
            {
                output.Write(data);
                output.Flush(flushToDisk: true);
            }

            File.Move(temporary, absolute, overwrite);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }
}
