// SPDX-License-Identifier: GPL-2.0-or-later
using System.Security.Cryptography;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Hosting;

/// <summary>
/// Names save files after their ROM file, for people to recognise. The name decides nothing:
/// each save says inside which game it belongs to, so a renamed ROM or save, or a save copied
/// in from elsewhere, is still found.
/// </summary>
internal static class SaveFolder
{
    private const string Extension = ".sav";
    private const string BootRomMark = " (BIOS)";
    private const int LongestName = 120;

    /// <summary>The game's save in <paramref name="directory"/>, or where its first one goes.</summary>
    /// <param name="directory">The folder of saves, which exists.</param>
    /// <param name="romName">The ROM's file name.</param>
    /// <param name="rom">The ROM file's contents.</param>
    /// <param name="fromBootRom">Whether the game starts through the reference BIOS, which has a save of its own.</param>
    public static string PathFor(string directory, string romName, ReadOnlySpan<byte> rom, bool fromBootRom)
    {
        byte[] hash = SHA256.HashData(rom);
        string mark = fromBootRom ? BootRomMark : "";
        string name = Readable(romName) + mark;
        string named = Path.Combine(directory, name + Extension);
        if (File.Exists(named) && SaveOwner.Matches(named, hash))
        {
            return named;
        }
        FileInfo? own = new DirectoryInfo(directory).EnumerateFiles("*" + Extension)
            .Where(file => Path.GetFileNameWithoutExtension(file.Name).Contains(BootRomMark, StringComparison.Ordinal) == fromBootRom
                && Belongs(file.FullName, hash))
            .MaxBy(file => file.LastWriteTimeUtc);
        if (own is not null)
        {
            return own.FullName;
        }
        // Another game's ROM file can have the same name.
        for (int number = 2; Path.Exists(named); number++)
        {
            named = Path.Combine(directory, $"{name} ({number}){Extension}");
        }
        return named;
    }

    // A file that cannot be read now must not keep other games from opening.
    private static bool Belongs(string path, byte[] hash)
    {
        try
        {
            return SaveOwner.Matches(path, hash);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string Readable(string romName)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string name = string.Concat(Path.GetFileNameWithoutExtension(romName)
            .Select(character => invalid.Contains(character) ? '_' : character));
        name = name[..Math.Min(name.Length, LongestName)].Trim(' ', '.');
        return name.Length == 0 ? "game" : name;
    }
}
