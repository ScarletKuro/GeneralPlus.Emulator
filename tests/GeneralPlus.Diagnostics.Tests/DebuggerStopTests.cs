// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Peripherals.Dma;
using GeneralPlus.Diagnostics.Debugging;
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

/// <summary>Stops at what the CPU does not do itself: words DMA moves, and interrupts.</summary>
public sealed class DebuggerStopTests
{
    private const uint Handler = 0x210;

    /// <summary>A program that starts a transfer of four words from 0x0400 with its second instruction.</summary>
    private static Gpl951xx Transfer(ushort destination)
    {
        Gpl951xx machine = TestMachine.Create();
        for (uint index = 0; index < 4; index++)
        {
            machine.Bus.Write(0x0400 + index, (ushort)(0xa0 + index));
        }
        machine.Bus.Write(0x7a81, 0x0400);
        machine.Bus.Write(0x7a82, destination);
        machine.Bus.Write(0x7a83, 4);
        machine.Bus.Memory[2] = 0x7a80; // [0x7a80] = r1 enables channel 0
        machine.Bus.Memory[3] = 0xee41; // jump to self
        return machine;
    }

    private static DebugSession Session(Gpl951xx machine) => new(machine, TestMachine.Controls("chiikawa"));

    [Fact]
    public void AWatchpointStopsAtAWordDmaWrites()
    {
        DebugSession debugger = Session(Transfer(0x0500));
        debugger.Watchpoints.Add(new MemoryWatchpoint(0x0502));

        DebugStop stop = debugger.Run(100);

        Assert.Equal("watchpoint", stop.Reason);
        Assert.NotNull(stop.Access);
        Assert.Equal((0x0502u, (ushort)0xa2, true, 1u), (stop.Access.Address, stop.Access.Value, stop.Access.Write, stop.Access.ProgramCounter));
        Assert.Equal(new DmaWord(0, 0x0402, 0x0502, 0xa2), stop.Access.Dma);
        Assert.Equal(2, stop.Steps);
    }

    [Fact]
    public void AWatchpointStopsAtAWordDmaReads()
    {
        DebugSession debugger = Session(Transfer(0x0500));
        debugger.Watchpoints.Add(new MemoryWatchpoint(0x0400, 4, "r", 0xa3));

        DebugStop stop = debugger.Run(100);

        Assert.NotNull(stop.Access);
        Assert.Equal((0x0403u, false), (stop.Access.Address, stop.Access.Write));
    }

    [Fact]
    public void AWatchpointIgnoresOtherDmaAndLeavesNoObserverBehind()
    {
        Gpl951xx machine = Transfer(0x0500);
        DebugSession debugger = Session(machine);
        debugger.Watchpoints.Add(new MemoryWatchpoint(0x0504));
        int seen = 0;
        machine.DmaMoved = _ => seen++;
        Action<DmaWord>? own = machine.DmaMoved;

        Assert.Equal("limit", debugger.Run(100).Reason);

        Assert.Equal(4, seen);
        Assert.Same(own, machine.DmaMoved);
    }

    [Fact]
    public void AWatchpointStopsAtACopyIntoSpriteMemory()
    {
        Gpl951xx machine = Transfer(0x0500);
        machine.Bus.Write(0x7070, 0x0400);
        machine.Bus.Write(0x7071, 0x20);
        machine.Bus.Memory[2] = 0x7072; // copies two words
        DebugSession debugger = Session(machine);
        debugger.Watchpoints.Add(new MemoryWatchpoint(0x7421));

        DebugStop stop = debugger.Run(100);

        Assert.NotNull(stop.Access);
        Assert.Equal(new DmaWord(DmaWord.SpriteCopy, 0x0401, 0x7421, 0xa1), stop.Access.Dma);
    }

    /// <summary>The program runs with timer A, on IRQ4, about to expire.</summary>
    private static Gpl951xx Timer()
    {
        Gpl951xx machine = TestMachine.Create();
        machine.Bus.Write(Handler, 0xee41); // jump to self
        machine.Cpu.VectorBase = 0x110;
        machine.Bus.Write(0x11c, (ushort)Handler);
        machine.Bus.Write(0x7a02, 0xc000);
        machine.Bus.Write(0x7a00, 0x6060);
        machine.Cpu.State.Registers[0] = 0x1000;
        machine.Cpu.State.EnableIrq = 1;
        return machine;
    }

    [Fact]
    public void AnInterruptStopsBeforeItsHandlerRuns()
    {
        Gpl951xx machine = Timer();
        DebugSession debugger = Session(machine);
        debugger.Interrupts.Add(InterruptLine.Parse("irq4"));
        Action<int>? own = machine.Cpu.InterruptAcknowledged;

        DebugStop stop = debugger.RunFrames(1);

        Assert.Equal(("interrupt", "irq4", Handler), (stop.Reason, stop.Interrupt, stop.ProgramCounter));
        Assert.Same(own, machine.Cpu.InterruptAcknowledged);
        Assert.Equal("frames", debugger.RunFrames(1).Reason);
    }

    [Fact]
    public void OtherInterruptsRunOn()
    {
        DebugSession debugger = Session(Timer());
        debugger.Interrupts.Add(InterruptLine.Parse("fiq"));
        debugger.Interrupts.Add(InterruptLine.Parse("irq5"));

        DebugStop stop = debugger.RunFrames(1);

        Assert.Equal("frames", stop.Reason);
        Assert.Null(stop.Interrupt);
        Assert.Equal(Handler, stop.ProgramCounter);
    }

    [Fact]
    public void SteppingThroughAnInterruptStopRunsAsWithoutIt()
    {
        Gpl951xx stopped = Timer();
        Gpl951xx plain = Timer();
        DebugSession debugger = Session(stopped);
        debugger.Interrupts.UnionWith(InterruptLine.All);
        debugger.Watchpoints.Add(new MemoryWatchpoint(0x0200));

        while (stopped.Frames < 2)
        {
            debugger.RunFrames(1);
        }
        var other = Session(plain);
        other.RunFrames(2);

        // Runs that stop part-way end at the same boundary.
        Assert.Equal(plain.Cycles, stopped.Cycles);
        Assert.Equal(plain.CreateDiagnosticState(), stopped.CreateDiagnosticState());
    }

    [Theory]
    [InlineData("irq8")]
    [InlineData("irq")]
    [InlineData("4")]
    public void UnknownInterruptsAreRefused(string name)
    {
        Assert.Throws<ArgumentException>(() => InterruptLine.Parse(name));
    }
}
