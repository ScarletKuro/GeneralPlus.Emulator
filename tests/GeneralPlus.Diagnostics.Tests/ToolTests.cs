// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Text.Json;
using GeneralPlus.Diagnostics.Scenarios;
using GeneralPlus.Diagnostics.Traces;
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

public sealed partial class ToolTests
{
    internal static string Game(TemporaryDirectory directory)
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
    public void ReplayRejectsWatchesOutsideRamBeforeWritingOutput()
    {
        using var directory = new TemporaryDirectory();
        string output = directory.File("output");
        var result = ToolProcess.Run("GeneralPlus.Replay", ["--rom", Game(directory), "--watch", "7000", "--output", output]);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("plain RAM", result.Error);
        Assert.False(Directory.Exists(output));
    }

    [Fact]
    public void ReplayRepeatsChecksStateAndWritesMachineReadableResults()
    {
        using var directory = new TemporaryDirectory();
        string game = Game(directory);
        string script = directory.File("play.txt");
        File.WriteAllText(script, "2 B\n2 -\n");
        string output = directory.File("output");
        var result = ToolProcess.Run("GeneralPlus.Replay", ["--rom", game, "--script", script, "--output", output, "--repeat", "2", "--watch", "6fff"]);
        Assert.True(result.ExitCode == 0, result.Error);
        using JsonDocument report = JsonDocument.Parse(File.ReadAllText(Path.Combine(output, "report.json")));
        Assert.True(report.RootElement.GetProperty("passed").GetBoolean());
        Assert.True(report.RootElement.GetProperty("deterministic").GetBoolean());
        Assert.Equal(4, report.RootElement.GetProperty("frames").GetInt32());
        Assert.True(File.Exists(Path.Combine(output, "frames.jsonl.gz")));
        var compare = ToolProcess.Run("GeneralPlus.Replay", ["--rom", game, "--script", script, "--output", directory.File("compare"), "--expect", output]);
        Assert.True(compare.ExitCode == 0, compare.Error);
    }

    /// <summary>A NAND image whose firmware is the given words, entered at 0x320.</summary>
    internal static string NandGame(TemporaryDirectory directory, params ushort[] program)
    {
        byte[] image = new byte[66 * 1024 * 1024];
        "PGandnandn"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x300);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(24), 1);
        for (int word = 0; word < program.Length; word++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(64 + (2 * word)), program[word]);
        }
        string game = directory.File("nand.bin");
        File.WriteAllBytes(game, image);
        return game;
    }

    [Fact]
    public void DebuggerStopsInspectsAndSavesNandBoards()
    {
        using var directory = new TemporaryDirectory();
        // r1 = 1; [0x0200] = r1; jump back to the first word.
        string game = NandGame(directory, 0x9241, 0xd319, 0x0200, 0xee44);
        string save = directory.File("stopped.sav");
        string picture = directory.File("screen.png");
        var stopped = ToolProcess.Run("GeneralPlus.Debug", ["--rom", game], $"""
            break 0x321
            run 10
            clear
            watch 0x200 1 w
            run 10
            clear
            trace 3
            input button.A 1
            state
            peripherals
            profile 1
            capture {picture}
            save {save}
            quit
            """);
        Assert.True(stopped.ExitCode == 0, stopped.Output);
        string output = stopped.Output.ReplaceLineEndings("\n");
        Assert.Contains("stop breakpoint after 1 steps, frame 0, pc 000321", output);
        Assert.Contains("write [000200] = 0001 by 000321", output);
        Assert.Contains("W[000200]=0001", output);
        Assert.Contains("nand command ff page 0 column 0, 0 bytes read\neeprom 0 bytes read, 0 written\n", output);
        Assert.Contains("not modelled none used", output);
        Assert.Contains("unanswered reads none\nread before written none\nread back only none", output);
        Assert.Contains("profile 1 frames, ", output);
        Assert.DoesNotContain("rtc", output);
        Assert.True(File.Exists(picture));

        var resumed = ToolProcess.Run("GeneralPlus.Debug", ["--rom", game, "--save", save], """
            memory 0x200
            state
            card-info
            """);
        Assert.Equal(1, resumed.ExitCode);
        output = resumed.Output.ReplaceLineEndings("\n");
        Assert.Contains("000200: 0001", output);
        Assert.Contains("frame 1, ", output);
        Assert.Contains("error: This device has no card slot.", output);
    }

    [Fact]
    public void ReplayComparesStepsAndResumesNandBoards()
    {
        using var directory = new TemporaryDirectory();
        string game = NandGame(directory, 0xee41);
        string script = directory.File("play.json");
        // The boot loader copies the page to 0x300; the loop's opcode lies 0x20 words in.
        ScenarioFile.Write(script, new ReplayScenario { Frames = 3, Assertions = [new(3, "ram", "0xee41", "0x320")] });
        string output = directory.File("output");

        var played = ToolProcess.Run("GeneralPlus.Replay", ["--rom", game, "--script", script, "--output", output, "--watch", "320"]);
        Assert.True(played.ExitCode == 0, played.Error);
        Assert.Single(Directory.GetFiles(output, "step-*.png"));
        Assert.Single(File.ReadAllLines(Path.Combine(output, "trace.txt")));

        string save = directory.File("nand.sav");
        string baseline = directory.File("baseline");
        var recorded = ToolProcess.Run("GeneralPlus.Replay",
            ["--rom", game, "--script", script, "--output", baseline, "--diagnostics", "--step-check", "--repeat", "2", "--export-save", save]);
        Assert.True(recorded.ExitCode == 0, recorded.Error);
        var expected = ToolProcess.Run("GeneralPlus.Replay", ["--rom", game, "--script", script, "--output", directory.File("same"), "--expect", baseline]);
        Assert.True(expected.ExitCode == 0, expected.Error);

        // The exported save continues where the replay ended.
        string later = directory.File("later.json");
        ScenarioFile.Write(later, new ReplayScenario { Frames = 1, Assertions = [new(1, "resumed", "true")] });
        var resumed = ToolProcess.Run("GeneralPlus.Replay", ["--rom", game, "--save", save, "--script", later, "--output", directory.File("resumed")]);
        Assert.True(resumed.ExitCode == 0, resumed.Error);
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
        FrameSnapshot? first;
        FrameSnapshot? second;
        string archive = Path.Combine(output, "frames.jsonl.gz");
        using (var reader = new FrameTraceReader(archive))
        {
            metadata = reader.Metadata;
            first = reader.Read();
            second = reader.Read();
        }
        Assert.NotNull(first);
        Assert.NotNull(second);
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
    public void TracesRejectBaselinePrefixes()
    {
        using var directory = new TemporaryDirectory();
        string game = Game(directory);
        string baseline = directory.File("before.trace");
        var first = ToolProcess.Run("GeneralPlus.Replay", ["--rom", game, "--seconds", "2", "--trace", baseline]);
        Assert.True(first.ExitCode == 0, first.Error);
        Assert.Equal(2, File.ReadAllLines(baseline).Length);
        var shorter = ToolProcess.Run("GeneralPlus.Replay", ["--rom", game, "--seconds", "1", "--expect-trace", baseline]);
        Assert.Equal(2, shorter.ExitCode);
        Assert.Contains("lengths differ", shorter.Error);
    }

    /// <summary>The attract input traces the same with and without an output directory's per-frame captures.</summary>
    [Fact]
    public void AttractTraceIsTheSameWithOrWithoutOutput()
    {
        using var directory = new TemporaryDirectory();
        string game = Game(directory);
        string output = directory.File("output");
        var full = ToolProcess.Run("GeneralPlus.Replay", ["--rom", game, "--seconds", "2", "--output", output, "--diagnostics"]);
        Assert.True(full.ExitCode == 0, full.Error);
        Assert.StartsWith("Host time per emulated second", full.Output.TrimEnd().Split('\n')[^1]);
        var bare = ToolProcess.Run("GeneralPlus.Replay", ["--rom", game, "--seconds", "2", "--expect-trace", Path.Combine(output, "trace.txt")]);
        Assert.True(bare.ExitCode == 0, bare.Error);
    }

    /// <summary>An image without the SPI boot header cannot run in independent mode: unsupported, so batch traces skip it.</summary>
    [Fact]
    public void HeaderlessImagesAreUnsupportedInIndependentMode()
    {
        using var directory = new TemporaryDirectory();
        string game = directory.File("headerless.bin");
        File.WriteAllBytes(game, new byte[0x100000]);
        var result = ToolProcess.Run("GeneralPlus.Replay", ["--rom", game, "--seconds", "1"]);
        Assert.Equal(4, result.ExitCode);
        Assert.Contains("GP-SPIF-HEADER", result.Error);
    }

    [Fact]
    public void SecondsAndScriptsAreExclusiveAndDiagnosticsNeedOutput()
    {
        using var directory = new TemporaryDirectory();
        string game = Game(directory);
        string script = directory.File("play.txt");
        File.WriteAllText(script, "2 -\n");
        Assert.Equal(1, ToolProcess.Run("GeneralPlus.Replay", ["--rom", game, "--script", script, "--seconds", "1"]).ExitCode);
        Assert.Equal(1, ToolProcess.Run("GeneralPlus.Replay", ["--rom", game, "--diagnostics"]).ExitCode);
    }

    /// <summary>Step-check compares every frame with instruction stepping; frames.csv records fast-forwarded instructions and allocations.</summary>
    [Fact]
    public void ReplayStepCheckMatchesAndRecordsFastForwardAndAllocations()
    {
        using var directory = new TemporaryDirectory();
        string game = Game(directory);
        string script = directory.File("play.txt");
        File.WriteAllText(script, "2 B\n2 -\n");
        string output = directory.File("output");
        var result = ToolProcess.Run("GeneralPlus.Replay", ["--rom", game, "--script", script, "--output", output, "--step-check"]);
        Assert.True(result.ExitCode == 0, result.Error);
        Assert.Contains("Instruction-stepped execution matched every frame.", result.Output);
        Assert.Contains("% fast-forwarded; ", result.Output);
        string[] rows = File.ReadAllLines(Path.Combine(output, "frames.csv"));
        Assert.Equal("frame,step,inputs,ms,instructions,skipped,allocated", rows[0]);
        Assert.Equal(5, rows.Length);
        using JsonDocument report = JsonDocument.Parse(File.ReadAllText(Path.Combine(output, "report.json")));
        Assert.True(report.RootElement.GetProperty("stepChecked").GetBoolean());
    }

    /// <summary>The debugger profiles where the CPU spends frames and traces instructions with their accesses.</summary>
    [Fact]
    public void DebuggerProfilesFramesAndTracesInstructions()
    {
        using var directory = new TemporaryDirectory();
        string game = Game(directory);
        var result = ToolProcess.Run("GeneralPlus.Debug", ["--rom", game], """
            profile 1
            trace 3
            quit
            """);
        Assert.True(result.ExitCode == 0, result.Error);
        string output = result.Output.ReplaceLineEndings("\n");
        Assert.Contains("> profile 1\nprofile 1 frames, ", output);
        Assert.Contains("\nregions (64 words):\n", output);
        Assert.Contains("\nregisters (per frame):", output);
        Assert.Contains("> trace 3\ntrace 3 instructions\n", output);
    }

    [Fact]
    public void DebuggerKeepsStateAcrossCommandsAndReportsErrorsInline()
    {
        using var directory = new TemporaryDirectory();
        string game = Game(directory);
        var result = ToolProcess.Run("GeneralPlus.Debug", ["--rom", game], """
            step 2
            state
            memory 0x70e0
            unknown
            frames 2
            quit
            """);
        Assert.Equal(1, result.ExitCode);
        string output = result.Output.ReplaceLineEndings("\n");
        Assert.Contains("> step 2\nstop limit after 2 steps", output);
        Assert.Contains("instructions 2,", output);
        Assert.Contains("0070e0: ", output);
        Assert.Contains("> unknown\nerror: Unknown command 'unknown'", output);
        Assert.Contains("stop frames, frame 2,", output);
        Assert.Contains("frame 2,", output);
        Assert.EndsWith("> quit\nbye", output.TrimEnd());
    }

    /// <summary>Labels name addresses in output, stand in for addresses in commands and persist in their file.</summary>
    [Fact]
    public void DebuggerLabelsPersistAndNameAddresses()
    {
        using var directory = new TemporaryDirectory();
        string game = Game(directory);
        string labels = directory.File("game.labels");
        string script = directory.File("play.txt");
        File.WriteAllText(script, "2 B\n1 -\n");
        var first = ToolProcess.Run("GeneralPlus.Debug", ["--rom", game, "--labels", labels], $"""
            step 1
            label 0x200 counter written by the loop
            watch counter 2 rw =0x1
            play {script}
            quit
            """);
        Assert.True(first.ExitCode == 0, first.Output);
        string output = first.Output.ReplaceLineEndings("\n");
        Assert.Contains("watchpoints [000200 counter]+2 rw =0001", output);
        Assert.Contains("played 3 of 3 frames\nstop frames", output);
        Assert.Equal("000200 counter written by the loop", File.ReadAllText(labels).Trim());

        var second = ToolProcess.Run("GeneralPlus.Debug", ["--rom", game, "--labels", labels], """
            labels
            label 0x9040 entry
            disasm entry 1
            break entry
            quit
            """);
        Assert.True(second.ExitCode == 0, second.Output);
        output = second.Output.ReplaceLineEndings("\n");
        Assert.Contains("> labels\n000200 counter  # written by the loop", output);
        Assert.Contains("entry:\n009040  ", output);
        Assert.Contains("jmp 9040  <entry>", output);
        Assert.Contains("breakpoints 009040 entry", output);
    }
}
