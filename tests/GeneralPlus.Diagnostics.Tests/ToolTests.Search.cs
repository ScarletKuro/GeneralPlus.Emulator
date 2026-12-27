// SPDX-License-Identifier: GPL-2.0-or-later
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

public sealed partial class ToolTests
{
    [Fact]
    public void TheDebuggerNarrowsASearchAndSurvivesWrongOnes()
    {
        using var directory = new TemporaryDirectory();

        var result = ToolProcess.Run("GeneralPlus.Debug", ["--rom", Game(directory)], """
            search changed
            search start 0x300 16
            search = 0
            search !=0
            search undo
            search -1
            search undo
            search sideways
            search = 70000
            search start 0x300
            search
            quit
            """);

        Assert.Equal(1, result.ExitCode);
        string output = result.Output.ReplaceLineEndings("\n");
        Assert.Contains("> search changed\nerror: No memory search runs", output);
        Assert.Contains("> search start 0x300 16\nsearch 16 words;", output);
        Assert.Contains("> search = 0\nsearch 16 words left\n[000300] = 0000 (0)", output);
        Assert.Contains("> search !=0\nsearch 0 words left", output);
        Assert.Contains("> search -1\nsearch 0 words left", output);
        Assert.Contains("> search sideways\nerror: Unknown search 'sideways'", output);
        Assert.Contains("> search = 70000\nerror: '70000' does not fit in a word.", output);
        Assert.Contains("> search start 0x300\nerror: ", output);
        Assert.Contains("> search\nsearch 16 words left", output);
    }
}
