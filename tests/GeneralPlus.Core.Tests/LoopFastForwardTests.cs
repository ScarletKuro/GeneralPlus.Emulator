// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl951;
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

    [Fact]
    public void LoopClosedByAProgramCounterLoadIsSkippedExactly()
    {
        // wait: r1 = [0x100]; cmp r1, 0; pc = wait
        ushort[] program = [0x9311, 0x0100, 0x4240, 0x9f0f, 0x8000];
        Gpl951xx batched = CreateMachine(program);
        Gpl951xx stepped = CreateMachine(program);

        AssertSameExecution(batched, stepped, frames: 2);

        Assert.True(batched.SkippedLoopInstructions > 0, "Loading the program counter closes a loop like a jump.");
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

    /// <summary>The compare comes out differently once in 65536 passes, which a skip must not pass.</summary>
    [Fact]
    public void CounterDecidingABranchIsSkippedUpToTheChange()
    {
        // r2 = [0x101]; r2 += 1; [0x101] = r2; cmp r2, 0x3f; jne +5; r3 = [0x102]; r3 += 1;
        // [0x102] = r3; r2 = 0; r1 = [0x100]; cmp r1, 0; je wait
        ushort[] program = [0x9511, 0x0101, 0x0441, 0xd512, 0x0101, 0x447f, 0x4e05, 0x9711, 0x0102, 0x0641, 0xd713, 0x0102,
            0x9440, 0x9311, 0x0100, 0x4240, 0x5e51];
        Gpl951xx batched = CreateMachine(program);
        Gpl951xx stepped = CreateMachine(program);

        AssertSameExecution(batched, stepped, frames: 4);

        Assert.True(batched.Bus.Memory[0x102] > 1, "The counter wrapped and matched again.");
        Assert.True(batched.SkippedLoopInstructions > batched.Instructions / 2, "Passes between matches were skipped.");
    }

    [Fact]
    public void CounterMaskedBeforeABranchIsNotSkipped()
    {
        // wait: r2 = [0x101]; r2 += 1; [0x101] = r2; test r2, 0x20; jne wait; r3 = [0x102]; r3 += 1; [0x102] = r3; jmp wait
        ushort[] program = [0x9511, 0x0101, 0x0441, 0xd512, 0x0101, 0xc460, 0x4e47, 0x9711, 0x0102, 0x0641, 0xd713, 0x0102, 0xee4d];
        Gpl951xx batched = CreateMachine(program);
        Gpl951xx stepped = CreateMachine(program);

        AssertSameExecution(batched, stepped, frames: 1);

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
    public void WordToggledEveryPassIsSkippedExactly()
    {
        // wait: r2 = [0x101]; r2 ^= 1; [0x101] = r2; r2 = 0; r1 = [0x100]; cmp r1, 0; je wait
        ushort[] program = [0x9511, 0x0101, 0x8441, 0xd512, 0x0101, 0x9440, 0x9311, 0x0100, 0x4240, 0x5e4a];
        Gpl951xx batched = CreateMachine(program);
        Gpl951xx stepped = CreateMachine(program);

        AssertSameExecution(batched, stepped, frames: 2);

        Assert.True(batched.SkippedLoopInstructions > 0, "The word only flips bit 0, so passes are skipped in pairs or singly.");
    }

    [Fact]
    public void WordChangedOtherThanByAddingOrTogglingIsNotSkipped()
    {
        // wait: r2 = [0x101]; r2 = -r2 (1, 0xffff, 1, ...: period two, but no exclusive-or); [0x101] = r2; r2 = 0; r1 = [0x100]; cmp r1, 0; je wait
        ushort[] program = [0x9511, 0x0101, 0x6502, 0xd512, 0x0101, 0x9440, 0x9311, 0x0100, 0x4240, 0x5e4a];
        Gpl951xx batched = CreateMachine(program);
        Gpl951xx stepped = CreateMachine(program);
        batched.Bus.Memory[0x101] = 1;
        stepped.Bus.Memory[0x101] = 1;

        AssertSameExecution(batched, stepped, frames: 1);

        Assert.Equal(0ul, batched.SkippedLoopInstructions);
    }

    /// <summary>
    /// An exclusive-or on a counter's starting value must not narrow it to the
    /// bits one pass changed: the carry into bit 15 is the exit, which a skip
    /// must not pass.
    /// </summary>
    [Fact]
    public void CounterPassedThroughAnExclusiveOrKeepsItsCarries()
    {
        // loop: r2 = [0x101]; r3 = r2; r3 ^= 1; r3 &= 0x8000; je +2; goto exit;
        // r2 += 1; [0x101] = r2; r2 = 0; r3 = 0; r1 = [0x100]; cmp r1, 0; je loop
        // exit: r3 = 1; [0x103] = r3; jmp exit + 3
        ushort[] program = [0x9511, 0x0101, 0x9702, 0x8641, 0xb70b, 0x8000, 0x5e02, 0xfe80, 0x8012, 0x0441, 0xd512,
            0x0101, 0x9440, 0x9640, 0x9311, 0x0100, 0x4240, 0x5e52, 0x9641, 0xd713, 0x0103, 0xee41];
        Gpl951xx batched = CreateMachine(program);
        Gpl951xx stepped = CreateMachine(program);
        batched.Bus.Memory[0x101] = 0x7ff0;
        stepped.Bus.Memory[0x101] = 0x7ff0;

        AssertSameExecution(batched, stepped, frames: 1);

        Assert.Equal(0x8000, batched.Bus.Memory[0x101]);
        Assert.Equal(1, batched.Bus.Memory[0x103]);
    }

    /// <summary>
    /// A heartbeat on a GPIO output: each pass flips bit 8 of port C's latch
    /// through the data register, then reads the port with that bit masked off.
    /// </summary>
    [Fact]
    public void GpioOutputToggledEveryPassIsSkippedExactly()
    {
        // wait: r1 = [0x7871]; r1 ^= 0x100; [0x7870] = r1; r1 = [0x7870]; r1 &= 0xff;
        // r2 = [0x100]; cmp r2, 0; je wait
        ushort[] program = [0x9311, 0x7871, 0x8309, 0x0100, 0xd319, 0x7870, 0x9311, 0x7870, 0xb309, 0x00ff,
            0x9511, 0x0100, 0x4440, 0x5e4e];
        Gpl951xx batched = CreateMachine(program);
        Gpl951xx stepped = CreateMachine(program);
        batched.Bus.Write(0x7872, 0x0100);
        stepped.Bus.Write(0x7872, 0x0100);

        AssertSameExecution(batched, stepped, frames: 2);

        Assert.True(batched.SkippedLoopInstructions > 0, "The pin drives nothing and its bit decides nothing.");
    }

    [Fact]
    public void ToggledGpioBitDecidingABranchIsNotSkipped()
    {
        // wait: r1 = [0x7871]; r1 ^= 0x100; [0x7870] = r1; r1 = [0x7870]; r1 &= 0x100; je +0; r1 = 0;
        // r2 = [0x100]; cmp r2, 0; je wait
        ushort[] program = [0x9311, 0x7871, 0x8309, 0x0100, 0xd319, 0x7870, 0x9311, 0x7870, 0xb309, 0x0100,
            0x5e00, 0x9240, 0x9511, 0x0100, 0x4440, 0x5e50];
        Gpl951xx batched = CreateMachine(program);
        Gpl951xx stepped = CreateMachine(program);
        batched.Bus.Write(0x7872, 0x0100);
        stepped.Bus.Write(0x7872, 0x0100);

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

    /// <summary>
    /// pop r1, r2 from [r1] first loads the pointer register with the counter,
    /// so the second pop reads from an address the counter decides. When that
    /// word is 1 the loop branches out and writes a marker.
    /// </summary>
    [Fact]
    public void PopThroughThePointerItLoadsIsNotTreatedAsClean()
    {
        // CountPass; r1 = 0x100; pop r1, r2 from [r1]; cmp r2, 1; jne +2; goto marker;
        // r1 = 0; r2 = 0; cmp r1, 0; goto wait.   marker (0x8040): r3 = 1; [0x103] = r3; jmp marker
        ushort[] main = [.. CountPass, 0x9309, 0x0100, 0x9091, 0x4441, 0x4e02, 0xfe80, 0x8040,
            0x9240, 0x9440, 0x4240, 0xfe80, 0x8000];
        var program = new ushort[0x44];
        main.CopyTo(program, 0);
        ((ushort[])[0x9641, 0xd713, 0x0103, 0xee41]).CopyTo(program, 0x40);
        Gpl951xx batched = CreateMachine(program);
        Gpl951xx stepped = CreateMachine(program);
        foreach (Gpl951xx machine in new[] { batched, stepped })
        {
            machine.Bus.Memory[0x101] = 0x300;
            machine.Bus.Memory[0x310] = 1;
        }

        AssertSameExecution(batched, stepped, frames: 2);

        Assert.Equal(1, stepped.Bus.Memory[0x103]);
    }

    /// <summary>
    /// The loop switches the flash bank and runs code from the banked window,
    /// where the two banks hold different first instructions: the one executed
    /// compares the counter, the other in the bank selected at the end clears a
    /// register. The proof must analyse the instruction that executed.
    /// </summary>
    [Fact]
    public void LoopSwitchingBanksIsAnalysedAsExecuted()
    {
        Gpl951xx batched = CreateBankedMachine();
        Gpl951xx stepped = CreateBankedMachine();

        AssertSameExecution(batched, stepped, frames: 1);

        Assert.Equal(1, stepped.Bus.Memory[0x103]);
    }

    private static Gpl951xx CreateBankedMachine()
    {
        var boot = new byte[MemoryBus.BootRomSize];
        void Place(uint address, ushort[] code)
        {
            for (int index = 0; index < code.Length; index++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan((int)(address - 0x8000 + index) * 2), code[index]);
            }
        }
        // 0x8080: CountPass; r1 = 2; [P_BankSwitch] = r1; cmp r1, 2; r2 = [0x101]; goto 0x200000
        Place(0x8080, [.. CountPass, 0x9242, 0xd311, 0x7810, 0x4242, 0x9511, 0x0101, 0xfea0, 0x0000]);
        Place(0x8020, [0xfe80, 0x8080]); // goto 0x8080
        Place(0x8040, [0x9641, 0xd713, 0x0103, 0xee41]); // marker: r3 = 1; [0x103] = r3; jmp marker
        Place(0x8fff, [0x8080]); // reset vector
        // Banked code: cmp r2, 0x10; jne +2; goto marker; r1 = 0; [P_BankSwitch] = r1; r2 = 0;
        // cmp r1, 0; goto 0x8020. Bank 0 holds r2 = 0 instead of the compare.
        ushort[] banked = [0x4450, 0x4e02, 0xfe80, 0x8040, 0x9240, 0xd311, 0x7810, 0x9440, 0x4240, 0xfe80, 0x8020];
        var flash = new byte[0x800000];
        for (int index = 0; index < banked.Length; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(flash.AsSpan(0x7ee000 + (index * 2)), banked[index]);
            BinaryPrimitives.WriteUInt16LittleEndian(flash.AsSpan(0x3ee000 + (index * 2)), index == 0 ? (ushort)0x9440 : banked[index]);
        }
        var machine = new Gpl951xx(boot, flash);
        machine.Bus.Write(0x7807, 0x8009); // 96 MHz PLL / 2 = 48 MHz.
        machine.Cpu.State.Registers[0] = 0x1000;
        return machine;
    }

    [Fact]
    public void LoopPollingSoundStatusIsSkippedUntilTheSampleEnds()
    {
        // wait: r1 = [0x7b8f]; cmp r1, 1; je wait
        // marker: r3 = 1; [0x103] = r3; jmp marker
        ushort[] program = [0x9311, 0x7b8f, 0x4241, 0x5e44, 0x9641, 0xd713, 0x0103, 0xee41];
        Gpl951xx batched = CreateSoundMachine(program);
        Gpl951xx stepped = CreateSoundMachine(program);

        AssertSameExecution(batched, stepped, frames: 3);

        Assert.Equal(1, stepped.Bus.Memory[0x103]);
        Assert.True(batched.SkippedLoopInstructions > 0, "The wait was fast-forwarded while the sample played.");
    }

    /// <summary>
    /// A counting wait while a looping voice plays the counter word itself
    /// from RAM: each sample tick hears the count of the moment.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void VoicePlayingRamTheLoopCountsInIsExact(bool pollsStatus)
    {
        // CountPass; then r1 = [0x7b8f]; cmp r1, 1 or r1 = [0x100]; cmp r1, 0; je loop
        ushort[] program = pollsStatus
            ? [0x9511, 0x0101, 0x0441, 0xd512, 0x0101, 0x9440, 0x9311, 0x7b8f, 0x4241, 0x5e4a]
            : [.. CountPass, 0x9311, 0x0100, 0x4240, 0x5e4a];
        Gpl951xx batched = CreateRamVoiceMachine(program);
        Gpl951xx stepped = CreateRamVoiceMachine(program);

        AssertSameExecution(batched, stepped, frames: 2);
    }

    /// <summary>A counting wait while a voice's automatic envelope loads its next step from that RAM.</summary>
    [Fact]
    public void EnvelopeLoadingRamTheLoopCountsInIsExact()
    {
        ushort[] program = [0x9511, 0x0101, 0x0441, 0xd512, 0x0101, 0x9440, 0x9311, 0x7b8f, 0x4241, 0x5e4a];
        Gpl951xx batched = CreateEnvelopeMachine(program);
        Gpl951xx stepped = CreateEnvelopeMachine(program);

        AssertSameExecution(batched, stepped, frames: 2);
    }

    /// <summary>A counting wait while a voice plays flash it never touches is still skipped.</summary>
    [Fact]
    public void CountingWaitWithAFlashVoiceIsSkipped()
    {
        // CountPass; r1 = [0x100]; cmp r1, 0; je wait
        ushort[] program = [.. CountPass, 0x9311, 0x0100, 0x4240, 0x5e4a];
        Gpl951xx batched = CreateSoundMachine(program);
        Gpl951xx stepped = CreateSoundMachine(program);

        AssertSameExecution(batched, stepped, frames: 2);

        Assert.True(batched.SkippedLoopInstructions > 0, "Sample ticks reading only flash can run in a batch.");
    }

    private static Gpl951xx CreateRamVoiceMachine(ushort[] program)
    {
        Gpl951xx machine = CreateMachine(program);
        machine.Bus.Memory[0x102] = 0xffff; // end marker: loop back to the counter
        machine.Bus.Write(0x7c00, 0x0101); // wave address: the counter word
        machine.Bus.Write(0x7c01, 0x6000); // 16-bit, looping
        machine.Bus.Write(0x7c02, 0x0100); // the word after it is played next
        machine.Bus.Write(0x7c03, 0x407f);
        machine.Bus.Write(0x7c05, 0x007f);
        machine.Bus.Write(0x7e00, 2);
        machine.Bus.Write(0x7e04, 0);
        machine.Bus.Write(0x7b81, 0x7f);
        machine.Bus.Write(0x7b95, 0xffff); // manual envelopes
        machine.Bus.Write(0x7b80, 1);
        return machine;
    }

    private static Gpl951xx CreateEnvelopeMachine(ushort[] program)
    {
        return CreateSoundMachine(program, machine =>
        {
            machine.Bus.Memory[0x100] = 0x0081; // envelope table: [0x100], then the counter
            machine.Bus.Write(0x7c04, 0x7f00);
            machine.Bus.Write(0x7c08, 0x0100); // envelope address
            machine.Bus.Write(0x7b86, 1);
            machine.Bus.Write(0x7b86, 0); // fastest envelope clock
            machine.Bus.Write(0x7b95, 0); // automatic envelopes
        });
    }

    /// <summary>
    /// A machine whose channel 0 plays a 16-bit one-shot from flash at one
    /// sample per sound frame: 2000 samples, about 1.7 video frames.
    /// </summary>
    private static Gpl951xx CreateSoundMachine(ushort[] program, Action<Gpl951xx>? configure = null)
    {
        var boot = new byte[MemoryBus.BootRomSize];
        for (int index = 0; index < program.Length; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(index * 2), program[index]);
        }
        BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(boot.Length - 2), 0x8000);
        var flash = new byte[0x100000];
        for (int index = 0; index < 2000; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(flash.AsSpan(index * 2), 0x1234);
        }
        BinaryPrimitives.WriteUInt16LittleEndian(flash.AsSpan(2000 * 2), 0xffff);
        var machine = new Gpl951xx(boot, flash);
        machine.Bus.Write(0x7807, 0x8009); // 96 MHz PLL / 2 = 48 MHz.
        machine.Cpu.State.Registers[0] = 0x1000;
        machine.Bus.Write(0x7c00, 0x9000); // wave address: flash word 0
        machine.Bus.Write(0x7c01, 0x5000); // 16-bit one-shot
        machine.Bus.Write(0x7c03, 0x407f);
        machine.Bus.Write(0x7c05, 0x007f);
        machine.Bus.Write(0x7e00, 2); // phase 0x20000: 70312.5 samples per second
        machine.Bus.Write(0x7e04, 0);
        machine.Bus.Write(0x7b81, 0x7f);
        machine.Bus.Write(0x7b95, 0xffff); // manual envelopes
        configure?.Invoke(machine);
        machine.Bus.Write(0x7b80, 1);
        return machine;
    }

    [Fact]
    public void LoopThatOnlyCountsInRamIsSkippedExactly()
    {
        // loop: r1 = [0x100]; r1 += 1; [0x100] = r1; jmp loop. R1 and the flags end changed, but are overwritten first.
        ushort[] program = [0x9311, 0x0100, 0x0241, 0xd311, 0x0100, 0xee46];
        Gpl951xx batched = CreateMachine(program);
        Gpl951xx stepped = CreateMachine(program);

        AssertSameExecution(batched, stepped, frames: 1);

        Assert.True(batched.SkippedLoopInstructions > 0, "Nothing the loop leaves behind reaches the next pass.");
    }

    [Fact]
    public void LoopCarryingARegisterIntoTheNextPassIsNotSkipped()
    {
        // loop: [0x101] = r1; r1 = [0x100]; r1 += 1; [0x100] = r1; jmp loop
        ushort[] program = [0xd311, 0x0101, 0x9311, 0x0100, 0x0241, 0xd311, 0x0100, 0xee48];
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

    /// <summary>A delay counting a register down, and an outer count of finished delays.</summary>
    [Theory]
    [InlineData(0x1b58, 1, 0x4e00)] // jne
    [InlineData(0x1b58, 1, 0x4e00, 0x5e00)] // a je in the pass, never taken
    [InlineData(0x0003, 1, 0x4e00)] // too short to skip, but the rounds only count
    [InlineData(0x0000, 1, 0x4e00)] // wraps: 65536 passes
    [InlineData(0x9000, 1, 0x7e00)] // jmi: ends at 0x7fff
    [InlineData(0x2005, 7, 0x1e00)] // jae: ends on a borrow
    [InlineData(0x9000, 3, 0xae00)] // jle: ends when it wraps to a positive value
    [InlineData(0x7003, 0x3f, 0x9e00)] // ja
    public void DelayCountingARegisterDownIsSkippedExactly(int start, int step, int repeat, int within = 0)
    {
        // delay: r2 = start
        // top:   nop; nop; r2 -= step; [jump to the next instruction]; nop; jump-condition top
        //        r3 = [0x101]; r3 += 1; [0x101] = r3; jmp delay
        ushort[] inner = within == 0 ? [] : [(ushort)within];
        ushort[] pass = [0xf165, 0xf165, (ushort)(0x2440 | step), .. inner, 0xf165];
        ushort[] program =
        [
            0x950a, (ushort)start, .. pass, (ushort)(repeat | 0x40 | (pass.Length + 1)),
            0x9711, 0x0101, 0x0641, 0xd712, 0x0101, (ushort)(0xee40 | (pass.Length + 9))
        ];
        // The handler clears the timer interrupt.
        ushort[] handler = [0x9309, 0xe060, 0xd311, 0x7a00, 0x9a98];
        Gpl951xx batched = CreateMachine(program, handler);

        AssertSameExecution(batched, CreateMachine(program, handler), frames: 3);

        bool skipsMost = batched.SkippedLoopInstructions > batched.Instructions / 2;
        if (repeat == 0x4e00)
        {
            Assert.True(skipsMost, "Most of a countdown to zero was skipped.");
        }
        else
        {
            // Another flag may change just before the end, which costs skips but no accuracy.
            Assert.NotEqual(0ul, batched.SkippedLoopInstructions);
        }
    }

    [Theory]
    [InlineData(0x2441, 0x4e43, 0x9684)] // r3 = r2: the counter copied
    [InlineData(0x2441, 0x4e43, 0x0641)] // r3 += 1: another register counts
    [InlineData(0x2441, 0x4e43, 0x2441)] // counted twice
    [InlineData(0x3441, 0x4e43, 0xf165)] // subtracts a borrow too
    public void DelayDoingAnythingElseIsNotSkipped(int count, int repeat, int other)
    {
        // delay: r2 = 0x1b58; top: other; count; jne top; jmp delay
        ushort[] program = [0x950a, 0x1b58, (ushort)other, (ushort)count, (ushort)repeat, 0xee46];
        Gpl951xx batched = CreateMachine(program);

        AssertSameExecution(batched, CreateMachine(program), frames: 2);

        Assert.Equal(0ul, batched.SkippedLoopInstructions);
    }

    /// <summary>A branch before the subtraction reads the flags of the previous pass.</summary>
    [Fact]
    public void DelayBranchingOnThePreviousPassIsNotSkipped()
    {
        // delay: r2 = 0x1b58; top: je next; next: r2 -= 1; jne top; jmp delay
        ushort[] program = [0x950a, 0x1b58, 0x5e00, 0x2441, 0x4e43, 0xee46];
        Gpl951xx batched = CreateMachine(program);

        AssertSameExecution(batched, CreateMachine(program), frames: 2);

        Assert.Equal(0ul, batched.SkippedLoopInstructions);
    }

    /// <summary>Random short passes, most of which the analysis must refuse, run as when stepped.</summary>
    [Fact]
    public void RandomRegisterDelaysMatchStepping()
    {
        var random = new Random(951);
        ulong skipped = 0;
        for (int run = 0; run < 150; run++)
        {
            ushort start = random.Next(3) == 0 ? (ushort)(0x8000 + random.Next(-3, 4)) : (ushort)random.Next(0x10000);
            var pass = new List<ushort>();
            int count = random.Next(1, 5);
            int counts = random.Next(count);
            for (int index = 0; index < count; index++)
            {
                pass.Add(index == counts ? (ushort)(0x2440 | random.Next(1, 64)) : Filler());
            }
            int condition = random.Next(15);
            ushort[] program =
            [
                0x950a, start, .. pass, (ushort)((condition << 12) | 0x0e40 | (pass.Count + 1)),
                0x9711, 0x0101, 0x0641, 0xd712, 0x0101, (ushort)(0xee40 | (pass.Count + 9))
            ];
            ushort[]? handler = random.Next(2) == 0 ? [0x9309, 0xe060, 0xd311, 0x7a00, 0x9a98] : null;
            Gpl951xx batched = CreateMachine(program, handler);

            AssertSameExecution(batched, CreateMachine(program, handler), frames: 1);

            skipped += batched.SkippedLoopInstructions;
        }
        Assert.NotEqual(0ul, skipped);

        // Mostly NOPs; jumps to the next instruction; changes to R2 and R3.
        ushort Filler() => random.Next(8) switch
        {
            0 => (ushort)((random.Next(15) << 12) | 0x0e00),
            1 => 0x9684,
            2 => (ushort)(0x0440 | random.Next(1, 4)),
            3 => 0x0641,
            _ => 0xf165
        };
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
            Assert.Equal<uint>(stepped.Cpu.State.Registers, batched.Cpu.State.Registers);
            // Sound state and output too: skipped sample ticks run in a batch.
            Assert.Equal(stepped.Audio, batched.Audio);
            Assert.Equal(stepped.CreateCheckpoint(), batched.CreateCheckpoint());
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
                BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(0x20 + (index * 2)), subroutine[index]);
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
