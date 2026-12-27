// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Diagnostics.Code;
using GeneralPlus.Diagnostics.Debugging;
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

public sealed class CodeExportTests
{
    private const int Routine = 0x400;
    private static readonly ushort[] _first = [0x9241, 0x9a90]; // r1 = 1, retf
    private static readonly ushort[] _second = [0x9242, 0x9443, 0x9a90]; // r1 = 2, r2 = 3, retf

    [Fact]
    public void ReplacedCodeReturnsToItsPlaceWhenNoOtherCodeRanThere()
    {
        using var directory = new TemporaryDirectory();
        Gpl951xx machine = Machine();
        var debugger = new DebugSession(machine, TestMachine.Controls("chiikawa")) { Recorder = new CodeRecorder() };
        Run(debugger, _first);
        machine.Bus.Memory.AsSpan(Routine, 0x40).Fill(0x1234);

        CodeExportSummary summary = Export(debugger, directory.File("export"));

        Assert.Equal(new CodeExportSummary(5, 1, 0), summary);
        Assert.Equal(_first, Words(directory.File("export/memory.bin"), Routine, 2));
        string[] list = File.ReadAllLines(directory.File("export/code.txt"));
        Assert.Contains("code\tmemory\t000401", list);
        Assert.Contains("function\tmemory\t000400\t-", list);
    }

    [Fact]
    public void CodeThatSharedItsPlaceBecomesAnOverlay()
    {
        using var directory = new TemporaryDirectory();
        Gpl951xx machine = Machine();
        var debugger = new DebugSession(machine, TestMachine.Controls("chiikawa")) { Recorder = new CodeRecorder() };
        Run(debugger, _first);
        Run(debugger, _second);
        // Code seen before is recognized instead of recorded again.
        Run(debugger, _first);
        Run(debugger, _second);

        CodeExportSummary summary = Export(debugger, directory.File("export"));

        Assert.Equal(1, summary.Overlays);
        Assert.Equal(_second, Words(directory.File("export/memory.bin"), Routine, 3));
        string[] list = File.ReadAllLines(directory.File("export/code.txt"));
        string[] overlay = Assert.Single(list, line => line.StartsWith("overlay", StringComparison.Ordinal)).Split('\t');
        int start = Convert.ToInt32(overlay[2], 16);
        Assert.Equal(_first, Words(directory.File($"export/{overlay[4]}"), Routine - start, 2));
        Assert.Contains($"code\t{overlay[1]}\t000401", list);
        Assert.Contains("code\tmemory\t000402", list);
        Assert.DoesNotContain($"code\t{overlay[1]}\t000402", list);
        Assert.Contains($"call\tmemory\t000000\t{overlay[1]}\t000400", list);
    }

    [Fact]
    public void ReplacingDataBesideCodeMakesNoOverlay()
    {
        using var directory = new TemporaryDirectory();
        Gpl951xx machine = Machine();
        var debugger = new DebugSession(machine, TestMachine.Controls("chiikawa")) { Recorder = new CodeRecorder() };
        Run(debugger, _first);
        machine.Bus.Memory[Routine + 0x10] = 0x5678;
        Run(debugger, _first);

        CodeExportSummary summary = Export(debugger, directory.File("export"));

        Assert.Equal(0, summary.Overlays);
        Assert.Equal([0x5678], Words(directory.File("export/memory.bin"), Routine + 0x10, 1));
    }

    [Fact]
    public void CalculatedCallsAndNamesAreListed()
    {
        using var directory = new TemporaryDirectory();
        Gpl951xx machine = Machine();
        ushort[] program = [0x970b, Routine, 0x9840, 0xf161]; // r3 = 0x0400, r4 = 0, call mr
        program.CopyTo(machine.Bus.Memory, 0);
        var debugger = new DebugSession(machine, TestMachine.Controls("chiikawa")) { Recorder = new CodeRecorder() };
        _first.CopyTo(machine.Bus.Memory, Routine);
        debugger.Run(4);

        CodeExport.Write(directory.File("export"), debugger.Recorder, machine,
            [new CodeName(Routine, "start_game", "after the title")], [new CodeName(0x7860, "P_IOA_Data")]);

        string[] list = File.ReadAllLines(directory.File("export/code.txt"));
        Assert.Contains("call\tmemory\t000003\tmemory\t000400", list);
        Assert.Contains("label\t000400\tstart_game\tafter the title", list);
        Assert.Contains("register\t007860\tP_IOA_Data", list);
        Assert.Throws<IOException>(() => Export(debugger, directory.File("export")));
    }

    [Fact]
    public void CallsLeadToTheVersionThatRan()
    {
        // Both versions start with the same instruction and differ after it.
        AssertCallsLeadToTheirVersion(0x400, [0x9443, 0x9241, 0x9a90], [0x9443, 0x9242, 0x9a90]);
    }

    [Fact]
    public void AnInstructionAcrossPagesBelongsToItsVersion()
    {
        // r1 = 0x1234 or 0x5678, with the number in the next page.
        AssertCallsLeadToTheirVersion(0x4ff, [0x9309, 0x1234, 0x9a90], [0x9309, 0x5678, 0x9a90]);
    }

    [Fact]
    public void AJumpWithItsTargetInTheNextPageBelongsToItsVersion()
    {
        // goto 0x600 or 0x700. Execution never gets to the page with the target's address, which alone differs.
        AssertCallsLeadToTheirVersion(0x4ff, [0xfe80, 0x600], [0xfe80, 0x700], memory =>
        {
            _first.CopyTo(memory, 0x600);
            _second.CopyTo(memory, 0x700);
        });
    }

    [Theory]
    [InlineData(0x290, 0x280)] // differs near the end
    [InlineData(0x590, 0x580)]
    [InlineData(0x1a00, 0x19f0)]
    [InlineData(0x1a00, 0x10)] // and near the start
    public void AFunctionBelongsToItsVersionHoweverLongItIs(int length, int difference)
    {
        ushort[] first = [.. Enumerable.Repeat((ushort)0x9241, length), 0x9a90];
        ushort[] second = [.. first];
        second[difference] = 0x9242;
        AssertCallsLeadToTheirVersion(0x480, first, second);
    }

    [Fact]
    public void ACallThatReachedTwoVersionsListsBoth()
    {
        using var directory = new TemporaryDirectory();
        var debugger = new DebugSession(Machine(), TestMachine.Controls("chiikawa")) { Recorder = new CodeRecorder() };
        Run(debugger, _first);
        Run(debugger, _second);

        Export(debugger, directory.File("export"));

        string[] calls = [.. File.ReadAllLines(directory.File("export/code.txt")).Where(line => line.StartsWith("call", StringComparison.Ordinal))];
        Assert.Equal(["call\tmemory\t000000\tmemory\t000400", "call\tmemory\t000000\toverlay_1_000400\t000400"], calls.Order());
    }

    /// <summary>Calls one version from 0, replaces it and calls the other from 3.</summary>
    private static void AssertCallsLeadToTheirVersion(
        int address, ushort[] first, ushort[] second, Action<ushort[]>? prepare = null)
    {
        using var directory = new TemporaryDirectory();
        Gpl951xx machine = TestMachine.Create();
        ushort[] program = [0xf040, (ushort)address, 0x9241, 0xf040, (ushort)address, 0x9241, 0xee47]; // the last jumps to 0
        program.CopyTo(machine.Bus.Memory, 0);
        prepare?.Invoke(machine.Bus.Memory);
        machine.Cpu.State.Registers[0] = 0x6000;
        var debugger = new DebugSession(machine, TestMachine.Controls("chiikawa")) { Recorder = new CodeRecorder() };
        first.CopyTo(machine.Bus.Memory, address);
        RunTo(debugger, 3);
        second.CopyTo(machine.Bus.Memory, address);
        RunTo(debugger, 0);

        CodeExportSummary summary = Export(debugger, directory.File("export"));

        Assert.Equal(1, summary.Overlays);
        string[] list = File.ReadAllLines(directory.File("export/code.txt"));
        string[] overlay = Assert.Single(list, line => line.StartsWith("overlay", StringComparison.Ordinal)).Split('\t');
        int start = Convert.ToInt32(overlay[2], 16);
        Assert.Equal(first, Words(directory.File($"export/{overlay[4]}"), address - start, first.Length));
        Assert.Equal(second, Words(directory.File("export/memory.bin"), address, second.Length));
        Assert.Contains($"function\t{overlay[1]}\t{address:x6}\t-", list);
        // The second call goes where its instruction says, so nothing is listed for it.
        Assert.Equal([$"call\tmemory\t000000\t{overlay[1]}\t{address:x6}"], list.Where(line => line.StartsWith("call", StringComparison.Ordinal)));
    }

    private static void RunTo(DebugSession debugger, uint address)
    {
        for (int steps = 0; steps == 0 || debugger.Machine.Cpu.ProgramCounter != address; steps++)
        {
            Assert.True(steps < 10_000, "The program does not get there.");
            debugger.Run(1);
        }
    }

    private static Gpl951xx Machine()
    {
        Gpl951xx machine = TestMachine.Create();
        ushort[] program = [0xf040, Routine, 0x9241, 0xee44]; // call 0x000400, r1 = 1, jump back to the call
        program.CopyTo(machine.Bus.Memory, 0);
        machine.Cpu.State.Registers[0] = 0x6000;
        return machine;
    }

    /// <summary>Loads a routine, then runs the program once around.</summary>
    private static void Run(DebugSession debugger, ushort[] routine)
    {
        ((Gpl951xx)debugger.Machine).Bus.Memory.AsSpan(Routine, 3).Clear();
        routine.CopyTo(((Gpl951xx)debugger.Machine).Bus.Memory, Routine);
        do
        {
            debugger.Run(1);
        }
        while (debugger.Machine.Cpu.ProgramCounter != 0);
    }

    private static CodeExportSummary Export(DebugSession debugger, string directory)
    {
        CodeRecorder? recorder = debugger.Recorder;
        Assert.NotNull(recorder);
        return CodeExport.Write(directory, recorder, debugger.Machine, [], []);
    }

    private static ushort[] Words(string path, int start, int count)
    {
        byte[] bytes = File.ReadAllBytes(path);
        return [.. Enumerable.Range(start, count).Select(word => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(word * 2)))];
    }
}
