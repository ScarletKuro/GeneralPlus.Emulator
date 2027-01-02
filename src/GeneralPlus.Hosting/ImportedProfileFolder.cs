// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Hosting;

/// <summary>The device profiles the player imported, kept as files in a folder for each chip family.</summary>
internal sealed class ImportedProfileFolder(string directory)
{
    private const string Extension = ".json";

    /// <summary>Adds the stored profiles to <paramref name="catalog"/>; <paramref name="problem"/> says why one is missing.</summary>
    public DeviceProfileCatalog AddTo(DeviceProfileCatalog catalog, out string? problem)
    {
        problem = null;
        if (!Directory.Exists(directory))
        {
            return catalog;
        }
        var stored = new List<(string Name, string Json)>();
        string? unreadable = null;
        foreach (string path in Directory.EnumerateFiles(directory, "*" + Extension, SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string name = Path.ChangeExtension(Path.GetRelativePath(directory, path), null).Replace('\\', '/');
            try
            {
                stored.Add((name, ConfigurationJson.ReadText(path)));
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                unreadable ??= $"The imported profile {name} could not be read: {exception.Message}";
            }
        }
        catalog = catalog.WithStoredImports(stored, out string? invalid);
        problem = unreadable ?? invalid;
        return catalog;
    }

    public void Store(string id, string json)
    {
        string path = PathOf(id);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        AtomicFile.Write(path, System.Text.Encoding.UTF8.GetBytes(json));
    }

    public void Remove(string id) => File.Delete(PathOf(id));

    private string PathOf(string id) => Path.Combine(directory, DeviceProfileCatalog.ImportName(id) + Extension);
}
