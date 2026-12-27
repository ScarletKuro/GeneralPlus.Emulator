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
