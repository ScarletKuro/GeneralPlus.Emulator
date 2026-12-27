// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json;
using GeneralPlus.Core.Storage;
using GeneralPlus.Diagnostics.Scenarios;
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

/// <summary>What the tools leave behind must belong to the run that reported it.</summary>
public sealed partial class ToolTests
{
    [Fact]
    public void AReplayLeavesNothingOfAnEarlierRunInItsOutput()
    {
        using var directory = new TemporaryDirectory();
        string game = Game(directory);
        string output = directory.File("output");
        string failing = directory.File("failing.json");
        ScenarioFile.Write(failing, new ReplayScenario { Frames = 5, Screenshots = [1, 2], Assertions = [new(4, "ram", "1", "0x100")] });
        var first = ToolProcess.Run("GeneralPlus.Replay", ["--rom", game, "--script", failing, "--output", output, "--diagnostics"]);
        Assert.Equal(2, first.ExitCode);
        Assert.True(File.Exists(Path.Combine(output, "frames.jsonl.gz")));
        Assert.NotEmpty(Directory.GetFiles(Path.Combine(output, "divergence")));
        string notes = Path.Combine(output, "notes.txt");
        File.WriteAllText(notes, "not written by the tool");

        string script = directory.File("play.json");
        ScenarioFile.Write(script, new ReplayScenario { Frames = 3 });
        var second = ToolProcess.Run("GeneralPlus.Replay", ["--rom", game, "--script", script, "--output", output]);

        Assert.True(second.ExitCode == 0, second.Error);
        Assert.False(File.Exists(Path.Combine(output, "frames.jsonl.gz")));
        Assert.False(Directory.Exists(Path.Combine(output, "divergence")));
        Assert.Equal("step-001-frame-00003.png", Path.GetFileName(Assert.Single(Directory.GetFiles(output, "*.png"))));
        Assert.True(File.Exists(notes));
    }

    [Fact]
    public void AReplayThatFailsItsTraceExportsNoSave()
    {
        using var directory = new TemporaryDirectory();
        string game = Game(directory);
        string trace = directory.File("wrong.trace");
        File.WriteAllText(trace, "0 other other 0 0 0\n");
        string save = directory.File("exported.sav");

        var result = ToolProcess.Run("GeneralPlus.Replay", ["--rom", game, "--seconds", "1", "--expect-trace", trace, "--export-save", save]);

        Assert.Equal(2, result.ExitCode);
        Assert.False(File.Exists(save));
    }

    /// <summary>The tools do not know when a guest's clock was right, so an app must not add the time since.</summary>
    [Fact]
    public void SavesOfTheToolsClaimNoTimeAway()
    {
        using var directory = new TemporaryDirectory();
        string game = Game(directory);
        string replayed = directory.File("replayed.sav");
        string debugged = directory.File("debugged.sav");
        var replay = ToolProcess.Run("GeneralPlus.Replay", ["--rom", game, "--seconds", "1", "--export-save", replayed]);
        Assert.True(replay.ExitCode == 0, replay.Error);
        var debug = ToolProcess.Run("GeneralPlus.Debug", ["--rom", game], $"frames 1\nsave {debugged}\nquit\n");
        Assert.True(debug.ExitCode == 0, debug.Output);

        foreach (string save in new[] { replayed, debugged })
        {
            SpiSession session = SpiSession.LoadFile(new CartridgeFile(game), null, save);
            Assert.True(session.RestoreSession());
            Assert.Null(session.OfflineSeconds(1_800_000_000));
        }
    }

    [Fact]
    public void DebuggerTakesNegativeInputsAndOutlivesABrokenScenario()
    {
        using var directory = new TemporaryDirectory();
        string script = directory.File("broken.json");
        File.WriteAllText(script, "{ \"frames\": ");

        var result = ToolProcess.Run("GeneralPlus.Debug", ["--rom", Game(directory)], $"""
            input motion.tilt -50
            input motion.tilt 0x10
            play {script}
            memory -1
            state
            quit
            """);

        Assert.Equal(1, result.ExitCode);
        string output = result.Output.ReplaceLineEndings("\n");
        Assert.DoesNotContain("'-50' is not a number", output);
        Assert.DoesNotContain("0x10' is not a number", output);
        Assert.Contains($"> play {script}\nerror: ", output);
        Assert.Contains("> memory -1\nerror: ", output);
        Assert.Contains("> state\nframe", output);
        Assert.EndsWith("> quit\nbye", output.TrimEnd());
    }
}
