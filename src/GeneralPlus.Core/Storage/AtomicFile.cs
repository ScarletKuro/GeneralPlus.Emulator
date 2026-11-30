// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Storage;

internal static class AtomicFile
{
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
