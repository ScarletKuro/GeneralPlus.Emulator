// SPDX-License-Identifier: GPL-2.0-or-later

namespace GeneralPlus.Devices;

/// <summary>Local file storage shared by native frontends: <c>HASH.bin</c> contents and <c>HASH.json</c> listings.</summary>
public sealed class CardFileStorage(string directory)
{
    /// <summary>Create a library in this directory.</summary>
    public CardLibrary CreateLibrary() => new(LoadAsync, StoreAsync, ListAsync);

    private string FilePath(string key)
    {
        if (key == "cards:index")
        {
            return Path.Combine(directory, "index.json");
        }
        (string prefix, string extension) = key.StartsWith("cardinfo:", StringComparison.Ordinal) ? ("cardinfo:", ".json")
            : key.StartsWith("card:", StringComparison.Ordinal) ? ("card:", ".bin")
            : throw new InvalidDataException("Invalid card storage key.");
        string hash = key[prefix.Length..];
        if (hash.Length != 64 || !hash.All(Uri.IsHexDigit))
        {
            throw new InvalidDataException("Invalid card storage key.");
        }
        return Path.Combine(directory, hash + extension);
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

    // Only listings are enumerated: HASH.json files, not the legacy index.
    private Task<IReadOnlyList<string>> ListAsync(string prefix)
    {
        if (prefix != "cardinfo:" || !Directory.Exists(directory))
        {
            return Task.FromResult<IReadOnlyList<string>>([]);
        }
        IReadOnlyList<string> keys = Directory.EnumerateFiles(directory, "*.json")
            .Select(Path.GetFileNameWithoutExtension)
            .OfType<string>()
            .Where(hash => hash.Length == 64 && hash.All(Uri.IsHexDigit))
            .Select(hash => prefix + hash)
            .ToArray();
        return Task.FromResult(keys);
    }
}
