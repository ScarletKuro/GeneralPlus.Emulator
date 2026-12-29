// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using GeneralPlus.Diagnostics.Debugging;
using GeneralPlus.Diagnostics.Scenarios;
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

    /// <summary>
    /// A watchpoint inside a helper reports the callers: main calls a helper,
    /// which calls the routine that writes.
    /// </summary>
    [Fact]
    public void StopsListTheReturnAddressesOfCallsInProgress()
    {
        var machine = TestMachine.Create();
        ushort[] memory = machine.Bus.Memory;
        memory[0x0000] = 0xf040; // call 0x000010
        memory[0x0001] = 0x0010;
        memory[0x0010] = 0xf040; // call 0x000020
        memory[0x0011] = 0x0020;
        memory[0x0020] = 0x9241; // r1 = 1
        memory[0x0021] = 0xd319; // [0x0200] = r1
        memory[0x0022] = 0x0200;
        machine.Cpu.State.Registers[0] = 0x6000;
        var debugger = new DebugSession(machine, TestMachine.Controls("chiikawa"));
        debugger.Watchpoints.Add(new MemoryWatchpoint(0x0200));

        DebugStop stop = debugger.Run(10);

        Assert.Equal("watchpoint", stop.Reason);
        Assert.Equal([0x0012u, 0x0002u], stop.CallStack);
        Assert.Equal(stop.CallStack, debugger.CallStack());
    }

    /// <summary>CALL MR takes its target from R3 and R4 and is one word, so it returns to the next word.</summary>
    [Fact]
    public void RegisterCallsListTheirReturnAddress()
    {
        var machine = TestMachine.Create();
        ushort[] memory = machine.Bus.Memory;
        memory[0x0000] = 0x970b; // r3 = 0x0020
        memory[0x0001] = 0x0020;
        memory[0x0002] = 0x9840; // r4 = 0
        memory[0x0003] = 0xf161; // call mr
        memory[0x0020] = 0x9241; // r1 = 1
        memory[0x0021] = 0xd319; // [0x0200] = r1
        memory[0x0022] = 0x0200;
        machine.Cpu.State.Registers[0] = 0x6000;
        var debugger = new DebugSession(machine, TestMachine.Controls("chiikawa"));
        debugger.Watchpoints.Add(new MemoryWatchpoint(0x0200));

        DebugStop stop = debugger.Run(10);

        Assert.Equal("watchpoint", stop.Reason);
        Assert.Equal([0x0004u], stop.CallStack);
    }

    /// <summary>
    /// A call that returned is not listed, though its frame is still in stack
    /// memory: main calls a helper that returns, then the routine that writes.
    /// </summary>
    [Fact]
    public void ReturnedCallsLeaveTheCallStack()
    {
        var machine = TestMachine.Create();
        ushort[] memory = machine.Bus.Memory;
        memory[0x0000] = 0xf040; // call 0x000010, which returns at once
        memory[0x0001] = 0x0010;
        memory[0x0002] = 0xf040; // call 0x000020
        memory[0x0003] = 0x0020;
        memory[0x0010] = 0x9a90; // retf
        memory[0x0020] = 0x9241; // r1 = 1
        memory[0x0021] = 0xd319; // [0x0200] = r1
        memory[0x0022] = 0x0200;
        machine.Cpu.State.Registers[0] = 0x6000;
        var debugger = new DebugSession(machine, TestMachine.Controls("chiikawa"));
        debugger.Watchpoints.Add(new MemoryWatchpoint(0x0200));

        DebugStop stop = debugger.Run(10);

        Assert.Equal("watchpoint", stop.Reason);
        Assert.Equal([0x0004u], stop.CallStack);
    }

    [Fact]
    public void RunFramesStopsAtTheFrameBoundary()
    {
        var machine = TestMachine.Create();
        var debugger = new DebugSession(machine, TestMachine.Controls("chiikawa"));
        DebugStop stop = debugger.RunFrames(2);
        Assert.Equal("frames", stop.Reason);
        Assert.Equal(2ul, stop.Frame);
        Assert.Equal(2ul, machine.Frames);
    }

    [Fact]
    public void RunFramesStopsAtABreakpointBeforeTheBoundary()
    {
        var machine = TestMachine.Create();
        var debugger = new DebugSession(machine, TestMachine.Controls("chiikawa"));
        debugger.Breakpoints.Add(1);
        DebugStop stop = debugger.RunFrames(2);
        Assert.Equal("breakpoint", stop.Reason);
        Assert.Equal(1u, stop.ProgramCounter);
        Assert.Equal(0ul, machine.Frames);
    }

    /// <summary>A loop writes the watched word repeatedly; each hit is recorded with its callers.</summary>
    [Fact]
    public void CollectHitsRecordsEveryHitWithItsCallStack()
    {
        var machine = TestMachine.Create();
        ushort[] memory = machine.Bus.Memory;
        memory[0x0000] = 0xf040; // call 0x000010
        memory[0x0001] = 0x0010;
        memory[0x0010] = 0x9241; // r1 = 1
        memory[0x0011] = 0xd319; // [0x0200] = r1
        memory[0x0012] = 0x0200;
        memory[0x0013] = 0xee44; // jmp 0x000010
        machine.Cpu.State.Registers[0] = 0x6000;
        var debugger = new DebugSession(machine, TestMachine.Controls("chiikawa"));
        debugger.Watchpoints.Add(new MemoryWatchpoint(0x0200));

        DebugHits hits = debugger.CollectHits(3, 1000);

        Assert.Equal("count", hits.Reason);
        Assert.Equal(3, hits.Hits.Length);
        Assert.All(hits.Hits, hit =>
        {
            Assert.Equal(0x0200u, hit.Access.Address);
            Assert.Equal([0x0002u], hit.CallStack);
        });
    }

    /// <summary>A loop counts up into the watched word; only the write of the chosen value stops.</summary>
    [Fact]
    public void ValueWatchpointsStopOnlyAtThatValue()
    {
        var machine = TestMachine.Create();
        ushort[] memory = machine.Bus.Memory;
        memory[0x0000] = 0x0241; // r1 += 1
        memory[0x0001] = 0xd319; // [0x0200] = r1
        memory[0x0002] = 0x0200;
        memory[0x0003] = 0xee44; // jmp 0x000000
        machine.Cpu.State.Registers[1] = 0;
        var debugger = new DebugSession(machine, TestMachine.Controls("chiikawa"));
        debugger.Watchpoints.Add(new MemoryWatchpoint(0x0200, Value: 3));

        DebugStop stop = debugger.Run(100);

        Assert.Equal("watchpoint", stop.Reason);
        Assert.NotNull(stop.Access);
        Assert.Equal((ushort)3, stop.Access.Value);
        Assert.Equal((ushort)3, machine.Bus.Memory[0x0200]);
    }

    [Fact]
    public void PlayRunsTheScenarioFramesFromTheCurrentState()
    {
        var machine = TestMachine.Create();
        var debugger = new DebugSession(machine, TestMachine.Controls("chiikawa"));
        var scenario = new ReplayScenario { Frames = 3, Events = [new(1, InputActions.Release)] };

        DebugPlayed played = debugger.Play(scenario);

        Assert.Equal(3, played.Frames);
        Assert.Equal("frames", played.Stop.Reason);
        Assert.Equal(3ul, machine.Frames);
    }

    [Fact]
    public void PlayStopsAtABreakpointPartWayThrough()
    {
        var machine = TestMachine.Create();
        var debugger = new DebugSession(machine, TestMachine.Controls("chiikawa"));
        debugger.Breakpoints.Add(1);

        DebugPlayed played = debugger.Play(new ReplayScenario { Frames = 3 });

        Assert.Equal(0, played.Frames);
        Assert.Equal("breakpoint", played.Stop.Reason);
    }

    [Fact]
    public void CollectHitsStopsAtTheStepLimit()
    {
        var machine = TestMachine.Create();
        var debugger = new DebugSession(machine, TestMachine.Controls("chiikawa"));
        debugger.Watchpoints.Add(new MemoryWatchpoint(0x3000));
        DebugHits hits = debugger.CollectHits(1, 50);
        Assert.Equal("limit", hits.Reason);
        Assert.Equal(50, hits.Steps);
        Assert.Empty(hits.Hits);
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
        Assert.NotNull(stop.Access);
        Assert.Equal(0x200u, stop.Access.Address);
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

    /// <summary>A loop writing a hardware register: the profile names the loop's code and counts the register writes.</summary>
    [Fact]
    public void ProfileCountsLoopInstructionsAndRegisterAccesses()
    {
        var machine = TestMachine.Create();
        machine.Bus.Memory[2] = 0x780b; // the loop writes P_WatchDog_Clear
        var debugger = new DebugSession(machine, TestMachine.Controls("chiikawa"));

        DebugProfile profile = debugger.Profile(1);

        Assert.Equal("frames", profile.Stop.Reason);
        Assert.Equal(1ul, profile.Frames);
        Assert.True(profile.Instructions > 1000, "The loop runs throughout the frame.");
        DebugCount region = Assert.Single(profile.Regions);
        Assert.Equal(0u, region.Address);
        Assert.Equal(profile.Instructions, region.Count);
        Assert.Equal([0u, 1u, 3u], profile.Addresses.Select(address => address.Address).Order());
        DebugAccessCount register = Assert.Single(profile.Registers);
        Assert.Equal(0x780bu, register.Address);
        Assert.True(register.Write);
        // One write per three-instruction pass; the frame may end part-way through one.
        Assert.InRange(register.Count, profile.Instructions / 3, (profile.Instructions / 3) + 1);
    }

    /// <summary>The trace lists each instruction once with its data accesses, not the fetches of its own words.</summary>
    [Fact]
    public void TraceRecordsInstructionsWithTheirDataAccesses()
    {
        var machine = TestMachine.Create();
        var debugger = new DebugSession(machine, TestMachine.Controls("chiikawa"));

        DebugTrace trace = debugger.Trace(4);

        Assert.Equal("limit", trace.Stop.Reason);
        Assert.Equal([0u, 1u, 3u, 0u], trace.Steps.Select(step => step.Instruction.Address));
        Assert.Empty(trace.Steps[0].Accesses);
        var write = Assert.Single(trace.Steps[1].Accesses);
        Assert.Equal(0x0200u, write.Address);
        Assert.Equal(1, write.Value);
        Assert.True(write.Write);
        Assert.Equal(1u, write.ProgramCounter);
        Assert.Empty(trace.Steps[2].Accesses);
    }
}
