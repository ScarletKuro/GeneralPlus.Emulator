// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

/// <summary>RunFrame may skip loops that wait for the next edge; StepInstruction never does. Both must end in the same state.</summary>
public sealed class LoopFastForwardTests
{
    private const uint Program = 0x120000;
    private const uint Handler = 0x120100;

    /// <summary>
    /// A chip running the program from external memory. The vertical blank
    /// interrupt sets [0x100] to 1, and timer E clocks a DAC meanwhile.
    /// </summary>
    private static Gpl162xx Chip(params ushort[] program)
    {
        var image = new byte[528];
        "PGandnandn"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x300);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(24), 1);
        var chip = new Gpl162xx(image);
        // sp = 0x6000; int irq
        Load(chip, Program, [0x9108, 0x6000, 0xf141, .. program]);
        // r1 = 1; [0x100] = r1; [0x7063] = r1; reti
        Load(chip, Handler, [0x9309, 0x0001, 0xd311, 0x0100, 0xd311, 0x7063, 0x9a98]);
        // IRQ5 dispatches to 0x6ffa: goto the handler.
        Load(chip, 0x6ffa, [(ushort)(0xfe80 | (Handler >> 16)), unchecked((ushort)Handler)]);
        chip.Write(0x7062, 1);
        chip.Write(0x78e2, 0xf448); // timer E
        chip.Write(0x78e0, 0x2060);
        chip.Write(0x78f0, 0x2800); // DAC A, without its interrupt
        chip.Cpu.SetProgramCounter(Program);
        return chip;
    }

    private static void Load(Gpl162xx chip, uint address, ushort[] words)
    {
        foreach (ushort word in words)
        {
            chip.Write(address++, word);
        }
    }

    private static void AssertSameExecution(Gpl162xx batched, Gpl162xx stepped, int frames)
    {
        for (int frame = 0; frame < frames; frame++)
        {
            batched.RunFrame();
            ulong start = stepped.Frames;
            while (stepped.Frames == start)
            {
                stepped.StepInstruction();
            }
            Assert.Equal(stepped.CreateDiagnosticState(), batched.CreateDiagnosticState());
            Assert.Equal(stepped.Audio, batched.Audio);
        }
        Assert.Equal(0ul, stepped.SkippedLoopInstructions);
    }

    [Fact]
    public void WaitForInterruptFlagInExternalMemoryIsSkippedExactly()
    {
        // wait: r1 = [0x100]; cmp r1, 0; je wait
        //       r1 = 0; [0x100] = r1; r2 = [0x101]; r2 += 1; [0x101] = r2; jmp wait
        ushort[] program =
        [
            0x9311, 0x0100, 0x4240, 0x5e44,
            0x9309, 0x0000, 0xd311, 0x0100,
            0x9511, 0x0101, 0x0441, 0xd512, 0x0101, 0xee4e
        ];
        Gpl162xx batched = Chip(program);

        AssertSameExecution(batched, Chip(program), frames: 4);

        Assert.True(batched.Read(0x0101) >= 7, "The interrupt released the wait twice per frame.");
        Assert.True(batched.SkippedLoopInstructions > batched.Instructions / 2, "Most of the wait was skipped.");
    }

    [Fact]
    public void WaitClosedByAProgramCounterLoadIsSkippedExactly()
    {
        // wait: r1 = [0x100]; cmp r1, 0; je again
        //       r1 = 0; [0x100] = r1; r2 = [0x101]; r2 += 1; [0x101] = r2
        // again: pc = wait
        ushort[] program =
        [
            0x9311, 0x0100, 0x4240, 0x5e09,
            0x9309, 0x0000, 0xd311, 0x0100,
            0x9511, 0x0101, 0x0441, 0xd512, 0x0101,
            0x9f0f, unchecked((ushort)(Program + 3))
        ];
        Gpl162xx batched = Chip(program);

        AssertSameExecution(batched, Chip(program), frames: 4);

        Assert.True(batched.Read(0x0101) >= 7, "The interrupt released the wait twice per frame.");
        Assert.True(batched.SkippedLoopInstructions > batched.Instructions / 2, "Most of the wait was skipped.");
    }

    [Fact]
    public void WaitThatReadsARegisterIsNotSkipped()
    {
        // wait: r1 = [timer E count]; r1 = [0x100]; cmp r1, 0; je wait
        ushort[] program = [0x9311, 0x78e4, 0x9311, 0x0100, 0x4240, 0x5e46, 0xee47];
        Gpl162xx batched = Chip(program);

        AssertSameExecution(batched, Chip(program), frames: 2);

        Assert.Equal(0ul, batched.SkippedLoopInstructions);
    }

    /// <summary>
    /// A wait may read a port whose pins change only at edges, such as buttons. A receiver
    /// or an oscillator on the port changes with the time.
    /// </summary>
    [Theory]
    [InlineData(null, true)]
    [InlineData("receiver", false)]
    [InlineData("oscillator", false)]
    public void WaitForAButtonIsSkippedExactlyWhileItsPortIsSteady(string? part, bool skipped)
    {
        // wait: r1 = [port A]; r1 = r1 & 1; cmp r1, 0; je wait
        //       r2 = [0x101]; r2 += 1; [0x101] = r2; jmp wait
        ushort[] program =
        [
            0x9311, 0x7860, 0xb309, 0x0001, 0x4240, 0x5e46,
            0x9511, 0x0101, 0x0441, 0xd512, 0x0101, 0xee4c
        ];
        Gpl162xx batched = Connected();

        AssertSameExecution(batched, Connected(), frames: 3);

        Assert.True(batched.Read(0x0101) > 0, "The pin released the wait.");
        Assert.Equal(skipped, batched.SkippedLoopInstructions > batched.Instructions / 4);
        Assert.Equal(!skipped, batched.SkippedLoopInstructions == 0);

        Gpl162xx Connected()
        {
            Gpl162xx chip = Chip(program);
            // The pin goes high for a millisecond in every eight, within frames.
            const ulong period = 96_000 * 8;
            switch (part)
            {
                case "receiver":
                    chip.ConnectInfrared(new PortPin(1, 1), new PortPin(0, 0));
                    chip.InfraredReceived = time => time % period < period - 96_000;
                    break;
                case "oscillator":
                    chip.ConnectBlinker(new PortPin(0, 0), 5, new PortPin(1, 0));
                    chip.Write(0x786a, 1);
                    break;
                default:
                    chip.SampleInputs = time =>
                    {
                        chip.SetButton(0, time % period < period - 96_000, 0, 0);
                        chip.InputsRestUntil = time + 1000;
                    };
                    break;
            }
            return chip;
        }
    }

    /// <summary>
    /// A loop found not to repeat is left alone for a while, also when another such loop
    /// starts a multiple of 64 words away.
    /// </summary>
    [Fact]
    public void LoopsThatCannotBeSkippedAreNotRecordedOverAndOver()
    {
        // r1 = 63; do { [0x101] = rol([0x101]) + 1; r1 -= 1; } while (r1 != 0);
        ushort[] loop = [0x927f, 0x9511, 0x0101, 0x9582, 0x0441, 0xd512, 0x0101, 0x2241, 0x4e48];
        var program = new ushort[64 + loop.Length + 2];
        Array.Fill(program, (ushort)0xf165);
        loop.CopyTo(program, 0);
        loop.CopyTo(program, 64);
        // goto Program
        program[^2] = (ushort)(0xfe80 | (Program >> 16));
        program[^1] = unchecked((ushort)Program);
        Gpl162xx batched = Chip(program);

        AssertSameExecution(batched, Chip(program), frames: 3);

        Assert.InRange(batched.LoopRecordings.Recordings, 1u, 40u);
    }

    [Theory]
    [InlineData(0x000101)]
    [InlineData(0x000101, true)]
    [InlineData(0x007101)] // a register: not safe to repeat
    public void WaitThatCountsInMemoryIsSkippedExactly(int counter, bool pads = false)
    {
        // wait: r2 = [counter]; r2 += 1; [counter] = r2; jmp wait. R2 and the flags end changed.
        ushort[] nop = pads ? [0xf165] : [];
        ushort[] pass = [0x9511, (ushort)counter, 0x0441, 0xd512, (ushort)counter, .. nop];
        ushort[] program = [.. pass, (ushort)(0xee41 + pass.Length)];
        Gpl162xx batched = Chip(program);

        AssertSameExecution(batched, Chip(program), frames: 2);

        Assert.Equal(counter < 0x7000, batched.SkippedLoopInstructions > batched.Instructions / 2);
    }

    /// <summary>
    /// A delay as compilers write it: the counter and its limit on the stack,
    /// compared at the top, and an outer count of finished delays.
    /// </summary>
    [Theory]
    [InlineData(0x0000, 0x0003, 1, 0x8e00)] // too short to skip, but the rounds only count
    [InlineData(0x0000, 0x1000, 1, 0x8e00)] // jbe
    [InlineData(0x0003, 0x1000, 7, 0x8e00)] // steps over the limit
    [InlineData(0xf000, 0x0801, 3, 0x5e00)] // je, met only in the third round
    [InlineData(0x7000, 0x9000, 1, 0xbe00)] // jg: 0x7fff is followed by -0x8000
    [InlineData(0x1000, 0x0000, 0xffff, 0x5e00)] // counts down
    public void DelayLoopEndsAtItsLimit(int start, int limit, int step, int exit)
    {
        // bp = 0x5000
        // delay: r1 = start; [bp] = r1; r1 = limit; [bp+4] = r1
        // top:   r3 = [bp+4]; r4 = [bp]; cmp r3, r4; exit-condition done; nop; nop
        //        r4 = [bp]; r4 += step; [bp] = r4; jmp top
        // done:  r2 = [0x101]; r2 += 1; [0x101] = r2; jmp delay
        ushort[] program =
        [
            0x9b0d, 0x5000,
            0x9309, (ushort)start, 0xd200, 0x9309, (ushort)limit, 0xd204,
            0x9604, 0x9800, 0x4704, (ushort)(exit | 7), 0xf165, 0xf165,
            0x9800, 0x090c, (ushort)step, 0xd800, 0xee4b,
            0x9511, 0x0101, 0x0441, 0xd512, 0x0101, 0xee57
        ];
        Gpl162xx batched = Chip(program);

        AssertSameExecution(batched, Chip(program), frames: 3);

        Assert.True(batched.Read(0x0101) > 1, "The delay ended and started again.");
        Assert.True(batched.SkippedLoopInstructions > batched.Instructions / 2, "Most of the delays were skipped.");
    }

    [Theory]
    [InlineData(10, false)] // an operand of the loop
    [InlineData(0x200, true)]
    public void LoopCountingInExternalMemoryIsSkippedUnlessItIsItsCode(int offset, bool skipped)
    {
        const ushort bank = (ushort)(Program >> 16);
        ushort counter = (ushort)(Program + offset);
        // ds = bank; r4 = counter; wait: r2 = ds:[r4]; r2 += 1; ds:[r4] = r2; r3 = 0 (counted in when the counter is in the code); [0x101] = r3; jmp wait
        ushort[] program =
        [
            0xfe00 | bank, 0x990c, counter,
            0x94e4, 0x0441, 0xd4e4, 0x970b, 0x0000, 0xd713, 0x0101, 0xee48
        ];
        Gpl162xx batched = Chip(program);

        AssertSameExecution(batched, Chip(program), frames: 1);

        Assert.Equal(skipped, batched.Read(0x0101) == 0);
        Assert.Equal(skipped, batched.SkippedLoopInstructions > 0);
    }

    [Fact]
    public void RestoringWhileALoopIsRecordedAbandonsTheRecording()
    {
        ushort[] program = [0x9311, 0x0100, 0x4240, 0x5e44, 0xee45];
        Gpl162xx chip = Chip(program);
        byte[] start = chip.CreateCheckpoint();
        chip.RunFrame();
        byte[] expected = chip.CreateDiagnosticState();

        Assert.True(chip.TryRestoreCheckpoint(start, out string? error), error);
        chip.RunFrame();

        Assert.Equal(expected, chip.CreateDiagnosticState());
    }
}
