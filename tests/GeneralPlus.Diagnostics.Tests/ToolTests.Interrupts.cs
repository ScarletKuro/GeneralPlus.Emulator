// SPDX-License-Identifier: GPL-2.0-or-later
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

public sealed partial class ToolTests
{
    [Fact]
    public void TheDebuggerListsKeepsAndClearsInterruptStops()
    {
        using var directory = new TemporaryDirectory();

        var result = ToolProcess.Run("GeneralPlus.Debug", ["--rom", Game(directory)], """
            interrupt
            interrupt irq5
            interrupt fiq
            interrupt irq9
            bookmark here
            back
            interrupt
            interrupt off
            interrupt any
            clear
            state
            quit
            """);

        Assert.Equal(1, result.ExitCode);
        string output = result.Output.ReplaceLineEndings("\n");
        Assert.Contains("> interrupt\ninterrupts none", output);
        Assert.Contains("> interrupt irq5\ninterrupts irq5", output);
        Assert.Contains("> interrupt fiq\ninterrupts fiq, irq5", output);
        Assert.Contains("> interrupt irq9\nerror: Unknown interrupt 'irq9'", output);
        Assert.Contains("> interrupt\ninterrupts fiq, irq5", output);
        Assert.Contains("> interrupt off\ninterrupts none", output);
        Assert.Contains("> interrupt any\ninterrupts fiq, irq0, irq1, irq2, irq3, irq4, irq5, irq6, irq7", output);
        Assert.Contains("watchpoints none\ninterrupts none", output);
    }
}
