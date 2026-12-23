// SPDX-License-Identifier: GPL-2.0-or-later
using Xunit;

namespace GeneralPlus.Player.Tests;

/// <summary>Where the app keeps its files.</summary>
public sealed class PlayerDataTests
{
    [Fact]
    public void FilesAreKeptBesideTheApp()
    {
        string folder = Path.Combine(Path.GetTempPath(), "GeneralPlus-1.0");
        string expected = Path.Combine(folder, "GeneralPlusData");
        Assert.Equal(expected, PlayerData.BesideApp(folder + Path.DirectorySeparatorChar));
        Assert.Equal(expected, PlayerData.BesideApp(Path.Combine(folder, "GeneralPlus.app", "Contents", "MacOS") + Path.DirectorySeparatorChar));
        Assert.Equal(PlayerData.BesideApp(AppContext.BaseDirectory), PlayerData.FindDirectory());
    }

    [Fact]
    public void AFolderThatCannotBeWrittenIsNoticed()
    {
        string parent = Path.Combine(Path.GetTempPath(), "player-data-" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.True(PlayerData.CanWrite(parent));
            Assert.Empty(Directory.GetFileSystemEntries(parent));
            // A file in the folder's place stands for a protected location.
            string blocked = Path.Combine(parent, "blocked");
            File.WriteAllText(blocked, "");
            Assert.False(PlayerData.CanWrite(blocked));
        }
        finally
        {
            Directory.Delete(parent, recursive: true);
        }
    }
}
