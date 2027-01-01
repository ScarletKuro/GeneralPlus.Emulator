// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Peripherals.Dma;
using GeneralPlus.Core.Storage;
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
        Assert.Equal(new DmaAccess(0, 0x0502, 0xa2, true, 0x0402), stop.Access.Dma);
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
        machine.DmaAccessed = _ => seen++;
        Action<DmaAccess>? own = machine.DmaAccessed;

        Assert.Equal("limit", debugger.Run(100).Reason);

        Assert.Equal(8, seen);
        Assert.Same(own, machine.DmaAccessed);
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
        Assert.Equal(new DmaAccess(DmaAccess.SpriteCopy, 0x7421, 0xa1, true, 0x0401), stop.Access.Dma);
    }

    /// <summary>A transfer that splits words writes bytes, but reads whole words.</summary>
    [Theory]
    [InlineData(0x0400u, "r", 0x1234, true)]
    [InlineData(0x0400u, "r", 0x0034, false)]
    [InlineData(0x0500u, "w", 0x0034, true)]
    [InlineData(0x0501u, "w", 0x0012, true)]
    [InlineData(0x0500u, "w", 0x1234, false)]
    public void EachEndOfASplitWordKeepsItsOwnValue(uint address, string access, int value, bool hit)
    {
        Gpl951xx machine = Transfer(0x0500);
        machine.Bus.Write(0x0400, 0x1234);
        machine.Bus.Write(0x7a83, 1);
        machine.Bus.Memory[0] = 0x9309; // r1 = 0x2001: bytes at the destination
        machine.Bus.Memory[1] = 0x2001;
        machine.Bus.Memory[2] = 0xd319; // [0x7a80] = r1
        machine.Bus.Memory[3] = 0x7a80;
        machine.Bus.Memory[4] = 0xee41; // jump to self
        DebugSession debugger = Session(machine);
        debugger.Watchpoints.Add(new MemoryWatchpoint(address, 1, access, (ushort)value));

        Assert.Equal(hit ? "watchpoint" : "limit", debugger.Run(100).Reason);
        Assert.Equal((0x34, 0x12), (machine.Bus.Memory[0x0500], machine.Bus.Memory[0x0501]));
    }

    /// <summary>Bank 0 shows external memory at two addresses; a watchpoint on either sees CPU and DMA writes.</summary>
    [Theory]
    [InlineData(0x030000u, false)]
    [InlineData(0x230000u, false)]
    [InlineData(0x030000u, true)]
    [InlineData(0x230000u, true)]
    public void AWatchpointSeesAWordByItsOtherAddress(uint watched, bool dma)
    {
        var image = new byte[4 * 528];
        "PGandnandn"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x300);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(24), 1);
        var chip = new Gpl162xx(image);
        chip.Write(0x7810, 0);
        ushort[] program = dma
            ? [0x9241, 0xd319, 0x7a80, 0xee41] // r1 = 1; [0x7a80] = r1; jump to self
            : [0x9240, 0xd4e1, 0xee41]; // r1 = 0; ds:[r1] = r2; jump to self
        chip.Cpu.DataSegment = 3;
        if (dma)
        {
            chip.Write(0x7a81, 0x0400);
            chip.Write(0x7a82, 0);
            chip.Write(0x7a85, 3);
            chip.Write(0x7a83, 1);
        }
        for (uint index = 0; index < program.Length; index++)
        {
            chip.Write(0x300 + index, program[index]);
        }
        chip.Cpu.SetProgramCounter(0x300);
        var debugger = new DebugSession(chip, TestMachine.Controls("behero"));
        debugger.Watchpoints.Add(new MemoryWatchpoint(watched));

        DebugStop stop = debugger.Run(100);

        Assert.Equal("watchpoint", stop.Reason);
        Assert.NotNull(stop.Access);
        Assert.Equal((watched, dma), (stop.Access.Address, stop.Access.Dma is not null));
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
    public void AWatchpointSeesAFetchOfCodeGoneFromMemory()
    {
        const int BlockSize = 512 * 1024;
        const uint Watched = 0x9204;
        var image = new byte[2 * BlockSize];
        // In block 1: r1 = 0x01f8; [0x7841] = r1, which shows block 0 in its place; r2 = 0x1234; jump to self.
        ushort[] code = [0x9309, 0x01f8, 0xd311, 0x7841, 0x9509, 0x1234, 0xee41];
        for (int index = 0; index < code.Length; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(BlockSize + (2 * (0x9200 + index))), code[index]);
        }
        var machine = new Gpl162xx(image, CartridgeFormat.Rom);
        machine.ConnectRomAddressPins();
        machine.Write(0x787b, 0xfc00);
        machine.Write(0x787a, 0xfc00);
        machine.Write(0x7879, 0x0400);
        machine.Write(0x7841, 0);
        machine.Cpu.SetProgramCounter(0x9200);
        var debugger = new DebugSession(machine, TestMachine.Controls("behero"));
        debugger.Watchpoints.Add(new MemoryWatchpoint(Watched, 1, "r"));

        DebugStop stop = debugger.Run(4);

        Assert.Equal("watchpoint", stop.Reason);
        Assert.Equal(0x9206u, stop.ProgramCounter);
        Assert.NotNull(stop.Access);
        Assert.Equal(Watched, stop.Access.Address);
        Assert.Equal(0x9509, stop.Access.Value);
        Assert.Equal(0, machine.Peek(Watched));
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
