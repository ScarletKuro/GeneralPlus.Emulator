// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices.Profiles;
using Xunit;

namespace GeneralPlus.Player.Tests;

/// <summary>The profiles folder beside the app.</summary>
public sealed class PlayerProfilesTests : IDisposable
{
    private readonly string _directory = Path.Combine(Directory.CreateTempSubdirectory("player-profiles-").FullName, "profiles");

    public void Dispose()
    {
        Directory.Delete(Path.GetDirectoryName(_directory)!, recursive: true);
    }

    [Fact]
    public void TheAppComesWithItsProfilesAsFiles()
    {
        PlayerProfiles files = PlayerProfiles.Load(PlayerProfiles.DefaultDirectory);
        PlayerProfiles builtIn = PlayerProfiles.Load(_directory);

        Assert.True(Directory.Exists(PlayerProfiles.DefaultDirectory));
        Assert.Null(files.Problem);
        Assert.Null(builtIn.Problem);
        Assert.Equal(Ids(builtIn), Ids(files));
        Assert.False(Directory.Exists(Path.Combine(PlayerProfiles.DefaultDirectory, "gpl951xx", "drafts")));
    }

    [Fact]
    public void AnEditedFolderIsUsed()
    {
        Write("mine.json", """{"id":"mine","name":"My board","isDefault":true,"buttons":{"A":[{"port":"B","bit":0,"activeLow":true}]}}""");

        PlayerProfiles profiles = PlayerProfiles.Load(_directory);

        Assert.Null(profiles.Problem);
        Assert.Equal(["mine"], Ids(profiles));
    }

    [Theory]
    [InlineData("""{"id":"mine","name":""")]
    [InlineData("""{"id":"mine","name":"My board","butons":{}}""")]
    public void AMistakeIsNamedAndTheBuiltInProfilesAreUsed(string json)
    {
        Write("mine.json", json);

        PlayerProfiles profiles = PlayerProfiles.Load(_directory);

        Assert.NotNull(profiles.Problem);
        Assert.StartsWith("Invalid profile 'gpl951xx/mine.json'", profiles.Problem, StringComparison.Ordinal);
        Assert.True(profiles.Catalog.Profiles.Count > 1);
    }

    private void Write(string name, string json)
    {
        string family = Path.Combine(_directory, "gpl951xx");
        Directory.CreateDirectory(family);
        File.WriteAllText(Path.Combine(family, name), json);
    }

    private static string[] Ids(PlayerProfiles profiles)
    {
        return profiles.Catalog.Profiles.Select(profile => profile.Id).Order(StringComparer.Ordinal).ToArray();
    }
}
