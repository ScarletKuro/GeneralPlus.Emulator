// SPDX-License-Identifier: GPL-2.0-or-later
using Xunit;

namespace GeneralPlus.Player.Tests;

/// <summary>The command line.</summary>
public sealed class PlayerArgumentsTests
{
    [Fact]
    public void FoldersAndAGameCanBeNamed()
    {
        PlayerArguments arguments = PlayerArguments.Parse(["--profiles", "boards", "game.bin", "--data", "mine"]);

        Assert.Equal(Path.GetFullPath("boards"), arguments.ProfileDirectory);
        Assert.Equal(Path.GetFullPath("mine"), arguments.DataDirectory);
        Assert.Equal("game.bin", arguments.Rom);
        Assert.Equal(new PlayerArguments(PlayerData.DefaultDirectory), PlayerArguments.Parse([]));
    }
}
