// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Diagnostics.Scenarios;
using GeneralPlus.RuntimeBench;
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

public sealed class BenchmarkSectionTests
{
    private const int Frames = 61;

    private const string Board = """
        {"id":"board","name":"Board","isDefault":true,EXTRA
         "buttons":{"A":[{"port":"A","bit":2,"activeLow":true}],"B":[{"port":"A","bit":3,"activeLow":true}]}}
        """;

    [Fact]
    public void AButtonHeldAtTheFirstTimedFrameIsHeldInEveryRun()
    {
        HandheldControls controls = Load("gpl951xx", "");
        Gpl951xx machine = PortReader(controls);
        BenchmarkSection section = Section(machine, controls, new InputEvent(0, "button.A", 1));

        string first = section.Run().State;
        Assert.Equal(0, machine.Buttons[0] & 4);
        Assert.True(section.TryRewind());
        Assert.Equal(0, machine.Buttons[0] & 4);
        Assert.Equal(first, section.Run().State);
    }

    [Fact]
    public void RewindingLeavesNoKeyChangesOrPowerKeyPresses()
    {
        HandheldControls controls = Load("gpl951xx", "");
        // Key-change detection is on only after the button was used: wait for a press, then its release,
        // write 4 to 0x7867 and keep reading port A.
        Gpl951xx machine = Program(controls,
            0x9311, 0x7860, 0xb244, 0x4e44,
            0x9311, 0x7860, 0xb244, 0x5e44,
            0x9309, 0x0004, 0xd311, 0x7867,
            0x9311, 0x7860, 0xee43);
        BenchmarkSection section = Section(machine, controls, new InputEvent(0, "button.A", 1), new InputEvent(1, "button.A", 0));
        section.Run();
        Assert.Equal(4, machine.Bus.Memory[0x7867]);
        ushort flags = machine.Bus.Memory[0x78ab];
        Assert.True(section.TryRewind());
        Assert.Equal(flags, machine.Bus.Memory[0x78ab]);

        controls = DeviceProfileCatalog.Load([("gpl951xx/board.json", """
            {"id":"board","name":"Board","isDefault":true,"buttons":{"A":[{"type":"powerKey"}]}}
            """)]).Fallback;
        // The program writes the sleep command.
        machine = Program(controls, 0x9309, 0x500a, 0xd311, 0x780d, 0xee41);
        section = Section(machine, controls, new InputEvent(0, "button.A", 1), new InputEvent(1, "button.A", 0));
        Assert.True(machine.Sleeping);
        ulong cycles = machine.Cycles;
        section.Run();
        Assert.True(section.TryRewind());
        Assert.True(machine.Sleeping);
        Assert.Equal(cycles, machine.Cycles);
    }

    [Fact]
    public void AButtonStillHeldAfterARunIsReleasedForTheNext()
    {
        var image = new byte[0x20000];
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * 0xfff7), 0x9000);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * 0x9000), 0xee41);
        var machine = new Gpl162xx(image, CartridgeFormat.Rom);
        HandheldControls controls = Load("gpl162xx", "\"cartridge\":\"rom\",");
        controls.ConfigureHardware(machine);
        BenchmarkSection section = Section(machine, controls,
            new InputEvent(0, "button.A", 1), new InputEvent(Frames - 1, "button.B", 1));
        ushort before = machine.Buttons[0];

        section.Run();
        Assert.Equal(before & ~8, machine.Buttons[0]);
        Assert.True(section.TryRewind());
        Assert.Equal(before, machine.Buttons[0]);
    }

    [Fact]
    public void AnInputThatMovesOverTimeIsNotRewound()
    {
        HandheldControls controls = Load("gpl951xx", """
            "rotary":{"pins":[{"port":"A","bit":0,"activeLow":false},{"port":"A","bit":1,"activeLow":false}],"transitionsPerSecond":1},
            """);
        BenchmarkSection section = Section(PortReader(controls), controls, new InputEvent(0, "rotary.turn", 2));

        section.Run();
        Assert.False(section.TryRewind());
    }

    private static HandheldControls Load(string family, string extra)
        => DeviceProfileCatalog.Load([(family + "/board.json", Board.Replace("EXTRA", extra, StringComparison.Ordinal))]).Fallback;

    private static BenchmarkSection Section(IMachine machine, HandheldControls controls, params InputEvent[] events)
    {
        var scenario = new ReplayScenario { Frames = Frames, Events = [.. events] };
        return new BenchmarkSection(machine, () =>
        {
            var inputs = new DeviceInputs(machine, controls);
            inputs.Release();
            return new ScenarioPlayback(scenario, inputs);
        }, Frames, timedFrames: 1);
    }

    /// <summary>A machine that keeps copying port A to RAM.</summary>
    private static Gpl951xx PortReader(HandheldControls controls)
        => Program(controls, 0x9311, 0x7860, 0xd311, 0x0101, 0xee45);

    private static Gpl951xx Program(HandheldControls controls, params ushort[] program)
    {
        var boot = new byte[8192];
        for (int i = 0; i < program.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(2 * i), program[i]);
        }
        var machine = new Gpl951xx(boot);
        machine.Cpu.SetProgramCounter(0x8000);
        controls.ConfigureHardware(machine);
        return machine;
    }
}
