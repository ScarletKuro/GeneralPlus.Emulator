// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;
using GeneralPlus.Devices;
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

public sealed class DebuggerTests
{
    [Fact]
    public void BreakpointStopsBeforeInstructionAndStepCanLeaveIt()
    {
        var machine = TestMachine.Create();
        var debugger = new DebugSession(machine, TestMachine.Controls("chiikawa"));
        debugger.Breakpoints.Add(0);
        Assert.Equal("breakpoint", debugger.Run(10).Reason);
        Assert.Equal(0ul, machine.Instructions);
        DebugStop stop = debugger.Run(1, stopAtBreakpoints: false);
        Assert.Equal(1ul, machine.Instructions);
        Assert.Equal(1u, machine.Cpu.State.Registers[1]);
        Assert.Equal(1, stop.Steps);
    }

    [Fact]
    public void WatchpointSeesWritesThatNormallyBypassBus()
    {
        var machine = TestMachine.Create();
        var debugger = new DebugSession(machine, TestMachine.Controls("chiikawa"));
        debugger.Watchpoints.Add(new MemoryWatchpoint(0x200));
        DebugStop stop = debugger.Run(10);
        Assert.Equal("watchpoint", stop.Reason);
        Assert.Equal(2, stop.Steps);
        Assert.Equal((ushort)1, machine.Bus.Memory[0x200]);
        Assert.Equal(0x200u, stop.Access!.Address);
        Assert.True(stop.Access.Write);
    }

    [Fact]
    public void ReadWatchpointsIncludeInstructionFetchesAndRestoreAfterDisposal()
    {
        var machine = TestMachine.Create();
        var debugger = new DebugSession(machine, TestMachine.Controls("chiikawa"));
        debugger.Watchpoints.Add(new MemoryWatchpoint(0, Access: "r"));
        Assert.Equal("watchpoint", debugger.Run(1).Reason);
        debugger.Watchpoints.Clear();
        machine.StepInstruction();
        Assert.Equal((ushort)1, machine.Bus.Memory[0x200]);
    }

    [Fact]
    public void DebugInspectionDoesNotReadRngOrConsumePeripheralState()
    {
        var machine = TestMachine.Create();
        byte[] before = machine.CreateDiagnosticState();
        var debugger = new DebugSession(machine, TestMachine.Controls("chiikawa"));
        debugger.ReadMemory(0x7000, 0x1000);
        debugger.Disassemble(0x70e0, 2);
        Assert.Equal(before, machine.CreateDiagnosticState());
    }

    [Fact]
    public void SteppingAcrossFrameBoundaryKeepsCheckpointRestorable()
    {
        var stepped = TestMachine.Create();
        var normal = TestMachine.Create();
        while (stepped.Frames < 2)
        {
            stepped.StepInstruction();
        }
        normal.RunFrame();
        normal.RunFrame();
        Assert.Equal(normal.Instructions, stepped.Instructions);
        Assert.Equal(normal.Cycles, stepped.Cycles);
        Assert.Equal(normal.Audio, stepped.Audio);
        Assert.Equal(normal.CreateDiagnosticState(), stepped.CreateDiagnosticState());
        var restored = TestMachine.Create();
        Assert.True(restored.TryRestoreCheckpoint(stepped.CreateCheckpoint(), out string? error), error);
        restored.RunFrame();
        stepped.RunFrame();
        Assert.Equal(stepped.CreateDiagnosticState(), restored.CreateDiagnosticState());
    }

    [Theory]
    [InlineData(0xffff, "--", 1)]
    [InlineData(0x9241, "r1 = 01", 1)]
    [InlineData(0xf165, "nop", 1)]
    [InlineData(0x9a98, "reti", 1)]
    public void DisassemblerDecodesKnownInstructions(int opcode, string text, int length)
    {
        DisassembledInstruction decoded = UnspDisassembler.Decode(0x9000, address => address == 0x9000 ? (ushort)opcode : (ushort)0);
        Assert.Equal(text, decoded.Text);
        Assert.Equal(length, decoded.Words.Length);
    }

    [Fact]
    public void EveryBaseOpcodeCanBeDecodedWithRepresentativeExtensions()
    {
        foreach (ushort extension in new ushort[] { 0, 0x1234, 0xffff })
        {
            for (int opcode = 0; opcode <= ushort.MaxValue; opcode++)
            {
                DisassembledInstruction instruction = UnspDisassembler.Decode(0x9000, address => address == 0x9000 ? (ushort)opcode : extension);
                Assert.InRange(instruction.Words.Length, 1, 3);
                Assert.NotEmpty(instruction.Text);
            }
        }
    }

    [Fact]
    public void BackwardBranchFormattingPreservesUnsignedReferenceAddress()
    {
        Assert.Equal("jmp ffffffc2", UnspDisassembler.Decode(0, _ => 0xee7f).Text);
    }
}
