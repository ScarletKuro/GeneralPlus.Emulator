// SPDX-License-Identifier: GPL-2.0-or-later
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

public sealed partial class ToolTests
{
    [Fact]
    public void TheDebuggerGoesBackToBookmarksWithItsBreakpointsAndSearch()
    {
        using var directory = new TemporaryDirectory();

        var result = ToolProcess.Run("GeneralPlus.Debug", ["--rom", Game(directory)], $"""
            back
            bookmark
            bookmarks
            frames 3
            bookmark first
            search start 0x300 4
            break 0x3fff00
            frames 5
            bookmark second
            back first
            search same
            state
            back second
            back
            back third
            sound start
            back first
            sound stop {directory.File("sound")}
            bookmarks
            quit
            """);

        Assert.Equal(1, result.ExitCode);
        string output = result.Output.ReplaceLineEndings("\n");
        Assert.Contains("> back\nerror: There is no bookmark", output);
        Assert.Contains("> bookmark\nerror: bookmark needs a name.", output);
        Assert.Contains("> bookmarks\nno bookmarks", output);
        Assert.Contains("> bookmark first\nfirst: frame 3, pc ", output);
        Assert.Contains("> back first\nback at first: frame 3, pc ", output);
        Assert.Contains("> search same\nsearch 4 words left", output);
        Assert.Contains("> state\nframe 3, ", output);
        Assert.Contains("breakpoints 3fff00", output);
        Assert.Contains("> back second\nback at second: frame 8, pc ", output);
        Assert.Contains("> back\nback at second: frame 8, pc ", output);
        Assert.Contains("> back third\nerror: There is no bookmark 'third'", output);
        Assert.Contains("> back first\nerror: A sound recording runs", output);
    }
}
