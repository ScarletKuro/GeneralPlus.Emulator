// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Hardware;
using Xunit;

namespace GeneralPlus.Core.Tests;

/// <summary>
/// RunFrame may fast-forward loops that wait for the next edge; StepInstruction
/// never does. Identical results prove the fast-forward is exact.
/// </summary>
public sealed class LoopFastForwardTests
{
    [Fact]
    public void WaitForInterruptFlagIsSkippedExactly()
    {
        // wait: r1 = [0x100]; cmp r1, 0; je wait
        //       r1 = 0; [0x100] = r1; r2 = [0x101]; r2 += 1; [0x101] = r2; jmp wait
        // The timer interrupt handler sets [0x100] = 1.
        ushort[] program =
        [
            0x9311, 0x0100, 0x4240, 0x5e44,
            0x9309, 0x0000, 0xd311, 0x0100,
            0x9511, 0x0101, 0x0441, 0xd512, 0x0101, 0xee4e
        ];
        ushort[] handler = [0x9309, 0x0001, 0xd311, 0x0100, 0x9309, 0xe060, 0xd311, 0x7a00, 0x9a98];
        Gpl951xx batched = CreateMachine(program, handler);
        Gpl951xx stepped = CreateMachine(program, handler);

        AssertSameExecution(batched, stepped, frames: 3);

        Assert.True(batched.Bus.Memory[0x0101] > 100, "The interrupt released the wait loop repeatedly.");
        Assert.True(batched.SkippedLoopInstructions > 0, "The wait loop was fast-forwarded.");
    }

    [Fact]
    public void LoopCallingASubroutineIsSkippedWhenItsStackFrameRepeats()
    {
        // wait: call 0x8010; r1 = [0x100]; cmp r1, 0; je wait.   0x8010: retf
        ushort[] program = [0xf040, 0x8010, 0x9311, 0x0100, 0x4240, 0x5e46];
        Gpl951xx batched = CreateMachine(program, subroutine: [0x9a90]);
        Gpl951xx stepped = CreateMachine(program, subroutine: [0x9a90]);

        AssertSameExecution(batched, stepped, frames: 2);

        Assert.True(batched.SkippedLoopInstructions > 0, "Rewritten stack slots end each iteration unchanged.");
    }

    [Fact]
    public void LoopClosedByAFarGotoIsSkippedExactly()
    {
        // wait: r1 = [0x100]; cmp r1, 0; goto wait
        ushort[] program = [0x9311, 0x0100, 0x4240, 0xfe80, 0x8000];
        Gpl951xx batched = CreateMachine(program);
        Gpl951xx stepped = CreateMachine(program);

        AssertSameExecution(batched, stepped, frames: 2);

        Assert.True(batched.SkippedLoopInstructions > 0, "A far goto back closes a loop like a relative jump.");
    }

    /// <summary>An inner loop counts down to the same value every pass, so the outer pass repeats.</summary>
    [Fact]
    public void LoopWithAnInnerLoopIsSkippedWhenThePassRepeats()
    {
        // outer: r2 = 3; inner: r2 -= 1; jne inner; r1 = [0x100]; goto outer
        ushort[] program = [0x9443, 0x2441, 0x4e42, 0x9311, 0x0100, 0xfe80, 0x8000];
        Gpl951xx batched = CreateMachine(program);
        Gpl951xx stepped = CreateMachine(program);

        AssertSameExecution(batched, stepped, frames: 2);

        Assert.True(batched.SkippedLoopInstructions > 0, "The outer pass, inner loop included, is a fixed point.");
    }

    // wait: r2 = [0x101]; r2 += 1; [0x101] = r2; r2 = 0   (the counter, register reused)
    private static readonly ushort[] CountPass = [0x9511, 0x0101, 0x0441, 0xd512, 0x0101, 0x9440];

    [Theory]
    [InlineData(0x0000)]
    [InlineData(0xfff0)] // wraps during the skip
    public void WaitCountingItsPassesIsSkippedExactly(int start)
    {
        // CountPass; r1 = [0x100]; cmp r1, 0; je wait
        ushort[] program = [.. CountPass, 0x9311, 0x0100, 0x4240, 0x5e4a];
        Gpl951xx batched = CreateMachine(program);
        Gpl951xx stepped = CreateMachine(program);
        batched.Bus.Memory[0x101] = (ushort)start;
        stepped.Bus.Memory[0x101] = (ushort)start;

        AssertSameExecution(batched, stepped, frames: 2);

        Assert.True(batched.SkippedLoopInstructions > 0, "The counter only counts, so passes are skipped.");
    }

    /// <summary>
    /// A call right after the increment pushes its flags; they return with it,
    /// and a later call with clean flags overwrites the stack slot.
    /// </summary>
    [Fact]
    public void CounterFlagsPassingThroughACallStillSkip()
    {
        // CountPass; call sub; r1 = [0x100]; cmp r1, 0; call sub; je wait.   sub: retf
        ushort[] program = [.. CountPass, 0xf040, 0x8010, 0x9311, 0x0100, 0x4240, 0xf040, 0x8010, 0x5e4e];
        Gpl951xx batched = CreateMachine(program, subroutine: [0x9a90]);
        Gpl951xx stepped = CreateMachine(program, subroutine: [0x9a90]);

        AssertSameExecution(batched, stepped, frames: 2);

        Assert.True(batched.SkippedLoopInstructions > 0, "The pushed flags end overwritten by clean ones.");
    }

    [Fact]
    public void CounterDecidingABranchIsNotSkipped()
    {
        // r2 = [0x101]; r2 += 1; [0x101] = r2; cmp r2, 0x3f; jne +5; r3 = [0x102]; r3 += 1;
        // [0x102] = r3; r2 = 0; r1 = [0x100]; cmp r1, 0; je wait
        ushort[] program = [0x9511, 0x0101, 0x0441, 0xd512, 0x0101, 0x447f, 0x4e05, 0x9711, 0x0102, 0x0641, 0xd713, 0x0102,
            0x9440, 0x9311, 0x0100, 0x4240, 0x5e51];
        Gpl951xx batched = CreateMachine(program);
        Gpl951xx stepped = CreateMachine(program);

        AssertSameExecution(batched, stepped, frames: 2);

        Assert.Equal(0ul, batched.SkippedLoopInstructions);
    }

    [Fact]
    public void CounterUsedAsAnAddressIsNotSkipped()
    {
        // r2 = [0x101]; r2 += 1; [0x101] = r2; r1 = [r2]; r2 = 0; cmp r1, 0; je wait
        ushort[] program = [0x9511, 0x0101, 0x0441, 0xd512, 0x0101, 0x92c2, 0x9440, 0x4240, 0x5e49];
        Gpl951xx batched = CreateMachine(program);
        Gpl951xx stepped = CreateMachine(program);

        AssertSameExecution(batched, stepped, frames: 1);

        Assert.Equal(0ul, batched.SkippedLoopInstructions);
    }

    [Fact]
    public void WordChangedOtherThanByAddingIsNotSkipped()
    {
        // wait: r2 = [0x101]; r2 ^= 1; [0x101] = r2; r2 = 0; r1 = [0x100]; cmp r1, 0; je wait
        ushort[] program = [0x9511, 0x0101, 0x8441, 0xd512, 0x0101, 0x9440, 0x9311, 0x0100, 0x4240, 0x5e4a];
        Gpl951xx batched = CreateMachine(program);
        Gpl951xx stepped = CreateMachine(program);

        AssertSameExecution(batched, stepped, frames: 1);

        Assert.Equal(0ul, batched.SkippedLoopInstructions);
    }

    /// <summary>
    /// The increment's flags are pushed and popped back. Crossing 0x8000
    /// changes the flags left in the stack slot, but every pass writes the
    /// slot before reading it, and the pass run after each skip rewrites it.
    /// </summary>
    [Fact]
    public void CounterFlagsPushedAndPoppedSkipExactly()
    {
        // CountPass; push sr to [sp]; pop sr from [sp]; r1 = [0x100]; cmp r1, 0; je wait
        ushort[] program = [.. CountPass, 0xdc88, 0x9a88, 0x9311, 0x0100, 0x4240, 0x5e4c];
        Gpl951xx batched = CreateMachine(program);
        Gpl951xx stepped = CreateMachine(program);
        batched.Bus.Memory[0x101] = 0x7ff0;
        stepped.Bus.Memory[0x101] = 0x7ff0;

        AssertSameExecution(batched, stepped, frames: 1);

        Assert.True(batched.SkippedLoopInstructions > 0, "The stack slot is written before it is read.");
    }

    /// <summary>A word read first and rewritten as itself plus the counter grows faster than any constant step.</summary>
    [Fact]
    public void WordAccumulatingTheCounterIsNotSkipped()
    {
        // r2 = [0x101]; r2 += 1; [0x101] = r2; r3 = [0x102]; r3 += r2; [0x102] = r3;
        // r2 = 0; r3 = 0; r1 = [0x100]; cmp r1, 0; je wait
        ushort[] program = [0x9511, 0x0101, 0x0441, 0xd512, 0x0101, 0x9711, 0x0102, 0x0702, 0xd713, 0x0102,
            0x9440, 0x9640, 0x9311, 0x0100, 0x4240, 0x5e50];
        Gpl951xx batched = CreateMachine(program);
        Gpl951xx stepped = CreateMachine(program);

        AssertSameExecution(batched, stepped, frames: 1);

        Assert.Equal(0ul, batched.SkippedLoopInstructions);
    }

    [Fact]
    public void LoopChangingRamIsNotSkipped()
    {
        // loop: r1 = [0x100]; r1 += 1; [0x100] = r1; jmp loop
        ushort[] program = [0x9311, 0x0100, 0x0241, 0xd311, 0x0100, 0xee46];
        Gpl951xx batched = CreateMachine(program);
        Gpl951xx stepped = CreateMachine(program);

        AssertSameExecution(batched, stepped, frames: 1);

        Assert.Equal(0ul, batched.SkippedLoopInstructions);
    }

    [Fact]
    public void LoopPollingATimerCounterIsNotSkipped()
    {
        // loop: r1 = [0x7a04]; cmp r1, 0; jmp loop. The counter advances
        // between edges, so iterations are not repetitions.
        ushort[] program = [0x9311, 0x7a04, 0x4240, 0xee44];
        Gpl951xx batched = CreateMachine(program);
        Gpl951xx stepped = CreateMachine(program);
        foreach (Gpl951xx machine in new[] { batched, stepped })
        {
            machine.Bus.Write(0x7a02, 0x0000);
            machine.Bus.Write(0x7a00, 0x2061);
        }

        AssertSameExecution(batched, stepped, frames: 1);

        Assert.Equal(0ul, batched.SkippedLoopInstructions);
    }

    [Fact]
    public void LoopWritingAHardwareRegisterIsNotSkipped()
    {
        // loop: r1 = 0; [0x7063] = r1; jmp loop. Register writes have effects.
        ushort[] program = [0x9309, 0x0000, 0xd311, 0x7063, 0xee45];
        Gpl951xx batched = CreateMachine(program);
        Gpl951xx stepped = CreateMachine(program);

        AssertSameExecution(batched, stepped, frames: 1);

        Assert.Equal(0ul, batched.SkippedLoopInstructions);
    }

    private static void AssertSameExecution(Gpl951xx batched, Gpl951xx stepped, int frames)
    {
        for (int frame = 1; frame <= frames; frame++)
        {
            batched.RunFrame();
            while (stepped.Cycles < Gpl951xx.FrameCycles * (ulong)frame)
            {
                stepped.StepInstruction();
            }

            Assert.Equal(stepped.Cycles, batched.Cycles);
            Assert.Equal(stepped.Instructions, batched.Instructions);
            Assert.Equal(stepped.RomInstructions, batched.RomInstructions);
            Assert.Equal(stepped.Bus.Memory, batched.Bus.Memory);
            Assert.Equal(stepped.Cpu.State.Registers, batched.Cpu.State.Registers);
        }
        Assert.Equal(0ul, stepped.SkippedLoopInstructions);
    }

    private static Gpl951xx CreateMachine(ushort[] program, ushort[]? handler = null, ushort[]? subroutine = null)
    {
        var boot = new byte[MemoryBus.BootRomSize];
        for (int index = 0; index < program.Length; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(index * 2), program[index]);
        }
        if (subroutine is not null)
        {
            for (int index = 0; index < subroutine.Length; index++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(0x20 + index * 2), subroutine[index]);
            }
        }
        BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(boot.Length - 2), 0x8000);
        var machine = new Gpl951xx(boot);
        machine.Bus.Write(0x7807, 0x8009); // 96 MHz PLL / 2 = 48 MHz.
        machine.Cpu.State.Registers[0] = 0x1000;
        if (handler is not null)
        {
            for (int index = 0; index < handler.Length; index++)
            {
                machine.Bus.Write((uint)(0x200 + index), handler[index]);
            }
            machine.Cpu.VectorBase = 0x100;
            machine.Bus.Write(0x10c, 0x200);
            machine.Cpu.State.EnableIrq = 1;
            // Timer A at SYSCLK/2 with a 4096-tick period interrupts regularly.
            machine.Bus.Write(0x7a02, 0xf000);
            machine.Bus.Write(0x7a00, 0x6060);
        }
        return machine;
    }
}
