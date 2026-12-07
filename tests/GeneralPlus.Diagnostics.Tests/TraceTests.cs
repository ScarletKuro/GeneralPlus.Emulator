// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json;
using GeneralPlus.Diagnostics.Traces;
using GeneralPlus.Diagnostics.Traces.Divergence;
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

public sealed class TraceTests
{
    [Fact]
    public void StateComparisonFindsDifferencesWithEqualInstructionCounts()
    {
        using var directory = new TemporaryDirectory();
        var machine = TestMachine.Create();
        machine.RunFrame();
        FrameSnapshot baseline = FrameSnapshot.Capture(machine, 1);
        string path = directory.File("frames.jsonl.gz");
        using (var writer = new FrameTraceWriter(path, TestMachine.Metadata))
        {
            writer.Write(baseline);
        }
        machine.Bus.Memory[0x100] ^= 1;
        FrameSnapshot changed = FrameSnapshot.Capture(machine, 1);
        Assert.Equal(baseline.Fingerprint.Instructions, changed.Fingerprint.Instructions);
        using var verifier = new FrameVerifier(path, TestMachine.Metadata, directory.File("difference"));
        Assert.Throws<VerificationException>(() => verifier.Check(changed));
        Assert.Contains(DivergenceReport.Differences(baseline, changed), difference => difference.Address == 0x100 && difference.Space == "memory");
        Assert.True(File.Exists(directory.File("difference/expected.png")));
        Assert.True(File.Exists(directory.File("difference/actual.state")));
        Assert.True(File.Exists(directory.File("difference/difference.json")));
    }

    [Fact]
    public void SnapshotsWriteTheCpuRegisterFilesAsWordArrays()
    {
        var machine = TestMachine.Create();
        machine.Cpu.State.Registers[7] = 0x1234;
        machine.Cpu.State.SecondaryBank[3] = 0x0042;

        FrameSnapshot snapshot = FrameSnapshot.Capture(machine, 0);

        uint[]? registers = snapshot.Cpu.GetProperty("registers").Deserialize<uint[]>();
        uint[]? bank = snapshot.Cpu.GetProperty("secondaryBank").Deserialize<uint[]>();
        Assert.NotNull(registers);
        Assert.NotNull(bank);
        Assert.Equal(16, registers.Length);
        Assert.Equal(0x1234u, registers[7]);
        Assert.Equal([0u, 0u, 0u, 0x42u], bank);
        Assert.Equal(registers, snapshot.Registers);
    }

    [Fact]
    public void MissingAndExtraBaselineFramesFail()
    {
        using var directory = new TemporaryDirectory();
        var machine = TestMachine.Create();
        string path = directory.File("frames.jsonl.gz");
        using (var writer = new FrameTraceWriter(path, TestMachine.Metadata))
        {
            machine.RunFrame();
            writer.Write(FrameSnapshot.Capture(machine, 1));
            machine.RunFrame();
            writer.Write(FrameSnapshot.Capture(machine, 2));
        }
        using var verifier = new FrameVerifier(path, TestMachine.Metadata, directory.File("difference"));
        Assert.Throws<VerificationException>(verifier.Complete);
        using var reader = new FrameTraceReader(path);
        FrameSnapshot? first = reader.Read();
        FrameSnapshot? second = reader.Read();
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(1, first.Fingerprint.Frame);
        Assert.Equal(2, second.Fingerprint.Frame);
        Assert.Null(reader.Read());
    }

    [Fact]
    public void TraceMetadataCannotSilentlyCompareDifferentInputs()
    {
        using var directory = new TemporaryDirectory();
        string path = directory.File("frames.jsonl.gz");
        using (var writer = new FrameTraceWriter(path, TestMachine.Metadata))
        {
            writer.Write(FrameSnapshot.Capture(TestMachine.Create(), 1));
        }
        Assert.Throws<InvalidDataException>(() => new FrameVerifier(path, TestMachine.Metadata with { Profile = "other" }, directory.Path));
    }

    [Fact]
    public void InputLevelsAudioAndPaletteAffectFingerprints()
    {
        var machine = TestMachine.Create();
        FrameFingerprint before = FrameFingerprint.Capture(machine, 1);
        machine.Buttons[0] ^= 1;
        Assert.NotEqual(before.Machine, FrameFingerprint.Capture(machine, 1).Machine);
        machine.Audio.Add(1);
        Assert.NotEqual(before.Audio, FrameFingerprint.Capture(machine, 1).Audio);
        machine.Bus.Palette[10] ^= 1;
        Assert.NotEqual(before.Machine, FrameFingerprint.Capture(machine, 1).Machine);
    }

    [Fact]
    public void HardwareHistoryIsBoundedAndDisposalRestoresPreviousObserver()
    {
        var machine = TestMachine.Create();
        int observations = 0;
        machine.Bus.RegisterAccessed = (_, _, _) => observations++;
        using (var history = new HardwareHistory(machine, 2))
        {
            machine.Bus.Write(0x7810, 1);
            machine.Bus.Write(0x7810, 2);
            machine.Bus.Read(0x7810);
            Assert.Equal(2, history.Events.Length);
            Assert.Equal((ushort)2, history.Events[0].Value);
        }
        machine.Bus.Read(0x7810);
        Assert.Equal(4, observations);
    }
}
