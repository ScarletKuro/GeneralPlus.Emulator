// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json;

namespace GeneralPlus.Player;

/// <summary>
/// The player's folder: settings, saves and cards. One running player owns it, since two
/// would overwrite each other's saves.
/// </summary>
internal sealed class PlayerData : IDisposable
{
    private readonly FileStream _lock;

    /// <summary>The folder everything is kept in.</summary>
    public string Directory { get; }

    private string SettingsFile => Path.Combine(Directory, "settings.json");

    private PlayerData(string directory, FileStream ownership)
    {
        Directory = directory;
        _lock = ownership;
    }

    /// <summary>The current user's folder: local app data, ~/.local/share or ~/Library/Application Support.</summary>
    public static string DefaultDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create),
        "GeneralPlus");

    /// <summary>Take the folder. An <see cref="IOException"/> means that another player has it, or it cannot be written.</summary>
    public static PlayerData Open(string directory)
    {
        System.IO.Directory.CreateDirectory(directory);
        var ownership = new FileStream(Path.Combine(directory, "player.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
        return new PlayerData(directory, ownership);
    }

    /// <summary>The stored settings, or the defaults when there are none that can be read.</summary>
    public PlayerSettings LoadSettings()
    {
        try
        {
            using FileStream file = File.OpenRead(SettingsFile);
            return JsonSerializer.Deserialize(file, PlayerJsonContext.Default.PlayerSettings) ?? new PlayerSettings();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new PlayerSettings();
        }
    }

    /// <summary>Replace the stored settings.</summary>
    public void StoreSettings(PlayerSettings settings)
    {
        // Written beside the old file first: a crash must not leave half of one.
        string temporary = SettingsFile + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings, PlayerJsonContext.Default.PlayerSettings));
        File.Move(temporary, SettingsFile, overwrite: true);
    }

    /// <inheritdoc/>
    public void Dispose() => _lock.Dispose();
}
