// SPDX-License-Identifier: GPL-2.0-or-later

namespace GeneralPlus.Testing;

internal sealed class PersistenceTestDirectory : IDisposable
{
    public string Path { get; }

    public PersistenceTestDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"gpl951xx-persistence-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path);
    }

    public void Dispose()
    {
        // This test owns a unique flat directory. Never recursively delete a computed path.
        foreach (string file in Directory.EnumerateFiles(Path))
        {
            File.Delete(file);
        }
        Directory.Delete(Path, recursive: false);
    }
}
