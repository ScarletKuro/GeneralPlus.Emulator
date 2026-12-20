// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using GeneralPlus.Devices;
using GeneralPlus.Diagnostics.Scenarios;
using GeneralPlus.Diagnostics.Traces;
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

public sealed class ScenarioTests
{
    [Fact]
    public void RamAssertionsRespectTheSelectedLayout()
    {
        var layout = new UnspMemoryLayout(0x4000, 0x8000, 0xa000, 0x10000, 0x200000, 0x9fff);
        Assert.Equal(0x3fffu, AssertionEvaluator.ParseRamAddress("0x3fff", layout));
        Assert.Throws<FormatException>(() => AssertionEvaluator.ParseRamAddress("16384", layout));
    }

    [Fact]
    public void TextStepsBecomeOrderedPressAndReleaseEvents()
    {
        using var directory = new TemporaryDirectory();
        string path = directory.File("play.txt");
        File.WriteAllText(path, "# comment\n2 B\n3 A,B\n4 -\n");
        ReplayScenario scenario = ScenarioFile.Read(path, TestMachine.Controls("chiikawa"));
        Assert.Equal(9, scenario.Frames);
        Assert.Equal([2, 5, 9], scenario.Screenshots);
        Assert.Equal(new InputEvent(0, "button.B", 1), scenario.Events[0]);
        Assert.Equal(new InputEvent(2, "button.A", 1), scenario.Events[1]);
        Assert.Equal(2, scenario.Events.Count(input => input.Frame == 5 && input.Value == 0));
    }

    [Fact]
    public void LegacyCsvAllowsSpacesAndImportsSpecialInputSlots()
    {
        using var directory = new TemporaryDirectory();
        string path = directory.File("input.csv");
        File.WriteAllText(path, "5, 8, 0\n0,8,1\n");
        ReplayScenario scenario = ScenarioFile.Read(path, TestMachine.Controls("monster-ball"));
        Assert.Equal(new InputEvent(0, "microphone", 1), scenario.Events[0]);
        Assert.Equal(new InputEvent(5, "microphone", 0), scenario.Events[1]);
    }

    [Theory]
    [InlineData("punirunes", 3, "finger.contact")]
    [InlineData("kenshi-no-michi", 3, "sword.hold")]
    [InlineData("punirunes", 4, "direction.left")]
    public void LegacySlotsHaveSemanticNames(string profile, int button, string action)
    {
        Assert.Equal(action, TestMachine.Controls(profile).SlotAction(button));
    }

    [Fact]
    public void RecorderPreservesSameFrameOrderAndDoesNotDeduplicateGestures()
    {
        using var directory = new TemporaryDirectory();
        var scenario = new ReplayScenario { Name = "recording" };
        int frame = 0;
        var recorder = new ScenarioRecorder(scenario, directory.File("recording.json"), () => frame);
        recorder.Record(new InputCommand("button.B"));
        recorder.Record(new InputCommand("button.B"));
        recorder.Record(new InputCommand("motion.shake"));
        recorder.Record(new InputCommand("motion.shake"));
        frame = 2;
        recorder.Record(new InputCommand("release"));
        frame = 3;
        recorder.Record(new InputCommand("button.B"));
        recorder.Finish(3, FrameFingerprint.Capture(TestMachine.Create(), 3));
        ReplayScenario loaded = ScenarioFile.Read(directory.File("recording.json"), TestMachine.Controls("chiikawa"));
        Assert.Equal(4, loaded.Events.Count);
        Assert.Equal("button.B", loaded.Events[0].Action);
        Assert.Equal("motion.shake", loaded.Events[1].Action);
        Assert.Equal("motion.shake", loaded.Events[2].Action);
        Assert.Equal("release", loaded.Events[3].Action);
    }

    [Fact]
    public void RecordingAndPlaybackApplyTheSameFingerInputsAtTheSameFrames()
    {
        using var directory = new TemporaryDirectory();
        var live = TestMachine.Create("punirunes");
        var replay = TestMachine.Create("punirunes");
        var liveInputs = new DeviceInputs(live, TestMachine.Controls("punirunes"));
        var scenario = new ReplayScenario { Name = "finger", Frames = 4 };
        int frame = 0;
        var recorder = new ScenarioRecorder(scenario, directory.File("finger.json"), () => frame);
        liveInputs.Applied = recorder.Record;
        var observations = new List<FrameFingerprint>();
        for (; frame < 4; frame++)
        {
            if (frame == 0)
            {
                liveInputs.Apply(new InputCommand("finger.contact"));
                liveInputs.Apply(new InputCommand("direction.up"));
            }
            if (frame == 2)
            {
                liveInputs.Apply(new InputCommand("release"));
            }
            live.RunFrame();
            observations.Add(FrameFingerprint.Capture(live, frame + 1));
        }
        var playback = new ScenarioPlayback(scenario, new DeviceInputs(replay, TestMachine.Controls("punirunes")));
        for (frame = 0; frame < 4; frame++)
        {
            playback.BeforeFrame(frame);
            replay.RunFrame();
            Assert.Equal(observations[frame], FrameFingerprint.Capture(replay, frame + 1));
        }
    }

    [Fact]
    public void JsonScenarioPlaysOnlyWithTheProfileItNames()
    {
        using var directory = new TemporaryDirectory();
        string path = directory.File("play.json");
        ScenarioFile.Write(path, new ReplayScenario { Profile = "monster-ball", Frames = 2, Events = [new(1, "button.B")] });

        Assert.Equal("monster-ball", ScenarioFile.Read(path, TestMachine.Controls("monster-ball")).Profile);
        Assert.Throws<FormatException>(() => ScenarioFile.Read(path, TestMachine.Controls("monster-ball-gachitto")));
    }

    [Fact]
    public void UnsortedOrOutOfRangeJsonEventsAreRejected()
    {
        var scenario = new ReplayScenario { Frames = 2, Events = [new(1, "button.B"), new(0, "button.B", 0)] };
        Assert.Throws<FormatException>(scenario.Validate);
        scenario.Events = [new(2, "button.B")];
        Assert.Throws<FormatException>(scenario.Validate);
    }

    [Fact]
    public void IdentityChecksRejectWrongRomSaveProfileAndBootMode()
    {
        TraceMetadata metadata = TestMachine.Metadata;
        Assert.Throws<InvalidDataException>(() => metadata.Validate(new ReplayScenario { RomSha256 = "other" }));
        Assert.Throws<InvalidDataException>(() => metadata.Validate(new ReplayScenario { SaveSha256 = "other" }));
        Assert.Throws<InvalidDataException>(() => metadata.Validate(new ReplayScenario { Profile = "punirunes" }));
        Assert.Throws<InvalidDataException>(() => metadata.Validate(new ReplayScenario { BootMode = "reference" }));
    }

    [Fact]
    public void AssertionsCheckValuesAndRejectSideEffectingAddresses()
    {
        var machine = TestMachine.Create();
        machine.Bus.Memory[0x100] = 123;
        FrameFingerprint fingerprint = FrameFingerprint.Capture(machine, 1);
        Assert.Null(AssertionEvaluator.Check(new(1, "ram", "0x7b", "0x100"), machine, fingerprint, false));
        Assert.NotNull(AssertionEvaluator.Check(new(1, "ram", "124", "0x100"), machine, fingerprint, false));
        Assert.Null(AssertionEvaluator.Check(new(1, "rtcTicks", "0", Operator: "ge"), machine, fingerprint, false));
        Assert.Throws<FormatException>(() => AssertionEvaluator.Check(new(1, "ram", "0", "0x70e0"), machine, fingerprint, false));
    }
}
