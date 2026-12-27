// SPDX-License-Identifier: GPL-2.0-or-later
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

public sealed partial class ToolTests
{
    [Fact]
    public void TheDebuggerExportsTheCodeThatRan()
    {
        using var directory = new TemporaryDirectory();

        var result = ToolProcess.Run("GeneralPlus.Debug", ["--rom", Game(directory)], $"""
            export
            export stop {directory.File("early")}
            export start
            export start
            frames 2
            bookmark here
            back here
            frames 1
            export
            export stop
            load
            load {directory.File("none.sav")}
            save {directory.File("later.sav")}
            frames 4
            load {directory.File("later.sav")}
            export
            export stop {directory.File("code")}
            export
            quit
            """);

        Assert.Equal(1, result.ExitCode);
        string output = result.Output.ReplaceLineEndings("\n");
        Assert.Contains("> export\nnot recording code; export start begins", output);
        Assert.Contains("early\nerror: No code is being recorded", output);
        Assert.Contains("> export start\nerror: Code is being recorded already.", output);
        Assert.Contains("> export\nrecording code: ", output);
        Assert.Contains("> export stop\nerror: export stop needs a new directory.", output);
        Assert.Contains("> load\nerror: load needs a save's path.", output);
        Assert.Contains("none.sav\nerror: ", output);
        Assert.Contains("later.sav: frame 3, pc ", output);
        Assert.Contains("\nwrote ", output);
        Assert.True(File.Exists(directory.File("code/memory.bin")));
        Assert.Contains(File.ReadLines(directory.File("code/code.txt")), line => line.StartsWith("code\tmemory\t", StringComparison.Ordinal));
    }
}
