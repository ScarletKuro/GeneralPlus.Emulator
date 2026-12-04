// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Text.Json;
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

public sealed class ToolTests
{
    private static string Game(TemporaryDirectory directory)
    {
        byte[] image = new byte[0x100000];
        "GP-SPIF-HEADER--0123456789abcdef"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(0x7c), 0x9040);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(0x80), 0xee41);
        string path = directory.File("synthetic game.bin");
        File.WriteAllBytes(path, image);
        return path;
    }

    [Fact]
    public void ReplayRepeatsChecksStateAndWritesMachineReadableResults()
    {
        using var directory = new TemporaryDirectory();
        string game = Game(directory);
        string script = directory.File("play.txt");
        File.WriteAllText(script, "2 B\n2 -\n");
        string output = directory.File("output");
        var result = ToolProcess.Run("GeneralPlus.Replay", ["--rom", game, "--script", script, "--output", output, "--repeat", "2"]);
        Assert.True(result.ExitCode == 0, result.Error);
        using JsonDocument report = JsonDocument.Parse(File.ReadAllText(Path.Combine(output, "report.json")));
        Assert.True(report.RootElement.GetProperty("passed").GetBoolean());
        Assert.True(report.RootElement.GetProperty("deterministic").GetBoolean());
        Assert.Equal(4, report.RootElement.GetProperty("frames").GetInt32());
        Assert.True(File.Exists(Path.Combine(output, "frames.jsonl.gz")));
        var compare = ToolProcess.Run("GeneralPlus.Replay", ["--rom", game, "--script", script, "--output", directory.File("compare"), "--expect", output]);
        Assert.True(compare.ExitCode == 0, compare.Error);
    }

    [Fact]
    public void ReplayMismatchHasFailureExitAndFirstFrameArtifacts()
    {
        using var directory = new TemporaryDirectory();
        string game = Game(directory);
        string script = directory.File("play.txt");
        File.WriteAllText(script, "2 -\n");
        string output = directory.File("baseline");
        var recorded = ToolProcess.Run("GeneralPlus.Replay", ["--rom", game, "--script", script, "--output", output, "--diagnostics"]);
        Assert.True(recorded.ExitCode == 0, recorded.Error);
        TraceMetadata metadata;
        FrameSnapshot first;
        FrameSnapshot second;
        string archive = Path.Combine(output, "frames.jsonl.gz");
        using (var reader = new FrameTraceReader(archive))
        {
            metadata = reader.Metadata;
            first = reader.Read()!;
            second = reader.Read()!;
        }
        using (var writer = new FrameTraceWriter(archive, metadata))
        {
            writer.Write(first with { Fingerprint = first.Fingerprint with { Machine = "different hidden state" } });
            writer.Write(second);
        }
        string actual = directory.File("actual");
        var compared = ToolProcess.Run("GeneralPlus.Replay", ["--rom", game, "--script", script, "--output", actual, "--expect", output]);
        Assert.Equal(2, compared.ExitCode);
        Assert.Contains("frame 1", compared.Error);
        Assert.True(File.Exists(Path.Combine(actual, "divergence", "difference.json")));
        using JsonDocument failure = JsonDocument.Parse(File.ReadAllText(Path.Combine(actual, "report.json")));
        Assert.False(failure.RootElement.GetProperty("passed").GetBoolean());
    }

    [Fact]
    public void ScenarioAssertionsFailTheCommandAndSaveInputsAreNotOverwritten()
    {
        using var directory = new TemporaryDirectory();
        string game = Game(directory);
        string script = directory.File("assert.json");
        ScenarioFile.Write(script, new ReplayScenario { Frames = 2, Assertions = [new(1, "ram", "1", "0x100")] });
        var result = ToolProcess.Run("GeneralPlus.Replay", ["--rom", game, "--script", script, "--output", directory.File("output")]);
        Assert.Equal(2, result.ExitCode);
        Assert.Contains("actual 0", result.Error);
    }

    [Fact]
    public void OutputCannotOverwriteAScenarioAndFailedRerunsReplaceSuccessReports()
    {
        using var directory = new TemporaryDirectory();
        string game = Game(directory);
        string protectedScenario = directory.File("report.json");
        ScenarioFile.Write(protectedScenario, new ReplayScenario { Frames = 1 });
        byte[] source = File.ReadAllBytes(protectedScenario);
        var refused = ToolProcess.Run("GeneralPlus.Replay", ["--rom", game, "--script", protectedScenario, "--output", directory.Path]);
        Assert.Equal(1, refused.ExitCode);
        Assert.Equal(source, File.ReadAllBytes(protectedScenario));
        string script = directory.File("play.json");
        string output = directory.File("output");
        ScenarioFile.Write(script, new ReplayScenario { Frames = 1 });
        Assert.Equal(0, ToolProcess.Run("GeneralPlus.Replay", ["--rom", game, "--script", script, "--output", output]).ExitCode);
        ScenarioFile.Write(script, new ReplayScenario { Frames = 1, Assertions = [new(1, "ram", "1", "0x100")] });
        Assert.Equal(2, ToolProcess.Run("GeneralPlus.Replay", ["--rom", game, "--script", script, "--output", output]).ExitCode);
        using JsonDocument report = JsonDocument.Parse(File.ReadAllText(Path.Combine(output, "report.json")));
        Assert.False(report.RootElement.GetProperty("passed").GetBoolean());
    }

    [Fact]
    public void GameTraceRejectsBaselinePrefixes()
    {
        using var directory = new TemporaryDirectory();
        string game = Game(directory);
        string baseline = directory.File("before.trace");
        var first = ToolProcess.Run("GeneralPlus.GameTrace", ["--rom", game, "--seconds", "2", "--output", baseline]);
        Assert.True(first.ExitCode == 0, first.Error);
        var shorter = ToolProcess.Run("GeneralPlus.GameTrace", ["--rom", game, "--seconds", "1", "--expect", baseline]);
        Assert.Equal(2, shorter.ExitCode);
        Assert.Contains("lengths differ", shorter.Error);
    }

    [Fact]
    public void GameTraceAndReplayConsumeTheSameScenarioAndFrameArchive()
    {
        using var directory = new TemporaryDirectory();
        string game = Game(directory);
        string script = directory.File("play.json");
        ScenarioFile.Write(script, new ReplayScenario { Frames = 4, Events = [new(0, "button.B"), new(2, "button.B", 0)] });
        string output = directory.File("replay");
        var first = ToolProcess.Run("GeneralPlus.Replay", ["--rom", game, "--script", script, "--output", output, "--diagnostics"]);
        Assert.True(first.ExitCode == 0, first.Error);
        var trace = ToolProcess.Run("GeneralPlus.GameTrace", ["--rom", game, "--script", script, "--expect-frames", Path.Combine(output, "frames.jsonl.gz")]);
        Assert.True(trace.ExitCode == 0, trace.Error);
    }

    [Fact]
    public void DebuggerKeepsStateAcrossJsonAndTextCommandsAndReturnsStructuredErrors()
    {
        using var directory = new TemporaryDirectory();
        string game = Game(directory);
        var result = ToolProcess.Run("GeneralPlus.Debug", ["--rom", game], """
            {"id":1,"command":"step","count":2}
            state
            {"id":2,"command":"memory","address":"0x70e0","count":1}
            {"id":3,"command":"unknown"}
            quit
            """);
        Assert.Equal(1, result.ExitCode);
        string[] lines = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(5, lines.Length);
        using JsonDocument step = JsonDocument.Parse(lines[0]);
        using JsonDocument state = JsonDocument.Parse(lines[1]);
        using JsonDocument error = JsonDocument.Parse(lines[3]);
        Assert.Equal(2ul, step.RootElement.GetProperty("result").GetProperty("instructions").GetUInt64());
        Assert.Equal(2ul, state.RootElement.GetProperty("result").GetProperty("instructions").GetUInt64());
        Assert.False(error.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal(3, error.RootElement.GetProperty("id").GetInt32());
    }
}
