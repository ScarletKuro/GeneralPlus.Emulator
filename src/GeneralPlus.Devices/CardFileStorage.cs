// SPDX-License-Identifier: GPL-2.0-or-later

namespace GeneralPlus.Devices;

/// <summary>Local file storage shared by native frontends.</summary>
public sealed class CardFileStorage(string directory)
{
    /// <summary>Create a library in this directory.</summary>
    public CardLibrary CreateLibrary() => new(LoadAsync, StoreAsync);

    private string FilePath(string key)
    {
        string filename = key == "cards:index" ? "index.json"
            : key.StartsWith("card:", StringComparison.Ordinal) && key.Length == 69 && key.AsSpan(5).ToString().All(Uri.IsHexDigit)
                ? key[5..] + ".bin" : throw new InvalidDataException("Invalid card storage key.");
        return Path.Combine(directory, filename);
    }

    private Task<byte[]?> LoadAsync(string key)
    {
        string path = FilePath(key);
        return Task.FromResult(File.Exists(path) ? File.ReadAllBytes(path) : null);
    }

    private Task StoreAsync(string key, byte[] bytes)
    {
        Directory.CreateDirectory(directory);
        string path = FilePath(key);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, bytes);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
        return Task.CompletedTask;
    }
}
