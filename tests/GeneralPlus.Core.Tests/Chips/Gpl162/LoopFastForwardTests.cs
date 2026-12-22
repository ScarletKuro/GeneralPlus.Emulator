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
    private static Gpl16238B Chip(params ushort[] program)
    {
        var image = new byte[528];
        "PGandnandn"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x300);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(24), 1);
        var chip = new Gpl16238B(image);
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

    private static void Load(Gpl16238B chip, uint address, ushort[] words)
    {
        foreach (ushort word in words)
        {
            chip.Write(address++, word);
        }
    }

    private static void AssertSameExecution(Gpl16238B batched, Gpl16238B stepped, int frames)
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
        Gpl16238B batched = Chip(program);

        AssertSameExecution(batched, Chip(program), frames: 4);

        Assert.True(batched.Read(0x0101) >= 7, "The interrupt released the wait twice per frame.");
        Assert.True(batched.SkippedLoopInstructions > batched.Instructions / 2, "Most of the wait was skipped.");
    }

    [Fact]
    public void WaitThatReadsARegisterIsNotSkipped()
    {
        // wait: r1 = [timer E count]; r1 = [0x100]; cmp r1, 0; je wait
        ushort[] program = [0x9311, 0x78e4, 0x9311, 0x0100, 0x4240, 0x5e46, 0xee47];
        Gpl16238B batched = Chip(program);

        AssertSameExecution(batched, Chip(program), frames: 2);

        Assert.Equal(0ul, batched.SkippedLoopInstructions);
    }

    [Fact]
    public void WaitThatCountsInMemoryIsNotSkipped()
    {
        // wait: r2 = [0x101]; r2 += 1; [0x101] = r2; jmp wait
        ushort[] program = [0x9511, 0x0101, 0x0441, 0xd512, 0x0101, 0xee46];
        Gpl16238B batched = Chip(program);

        AssertSameExecution(batched, Chip(program), frames: 2);

        Assert.Equal(0ul, batched.SkippedLoopInstructions);
    }

    [Fact]
    public void RestoringWhileALoopIsRecordedAbandonsTheRecording()
    {
        ushort[] program = [0x9311, 0x0100, 0x4240, 0x5e44, 0xee45];
        Gpl16238B chip = Chip(program);
        byte[] start = chip.CreateCheckpoint();
        chip.RunFrame();
        byte[] expected = chip.CreateDiagnosticState();

        Assert.True(chip.TryRestoreCheckpoint(start, out string? error), error);
        chip.RunFrame();

        Assert.Equal(expected, chip.CreateDiagnosticState());
    }
}
