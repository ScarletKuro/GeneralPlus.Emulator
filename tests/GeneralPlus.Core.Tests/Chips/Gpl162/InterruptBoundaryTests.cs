// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

/// <summary>
/// Runs short guest programs with the vertical blank interrupt arriving at every cycle
/// before, during and after them. Single steps and whole frames must agree, and no
/// interrupt may be lost, repeated or leave the CPU stopped.
/// </summary>
public sealed class InterruptBoundaryTests
{
    private const uint Program = 0x3000;
    private const uint BlankHandler = 0x3100;
    private const uint DmaHandler = 0x3200;
    private const uint Blanks = 0x100;
    private const uint Passes = 0x101;
    private const uint DmaInterrupts = 0x102;
    private const uint Result = 0x103;
    private const int VerticalBlank = 1_600_000;
    private const int LongestProgram = 120;

    // idle: r1 = 0x5005; [0x780c] = r1 (WAIT); jmp idle
    private static readonly ushort[] Idle = [0x9309, 0x5005, 0xd311, 0x780c, 0xee45];

    private static Gpl162xx Chip(int cyclesToBlank, ushort[] program, Action<Gpl162xx>? prepare)
    {
        var image = new byte[528];
        "PGandnandn"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x300);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(24), 1);
        var chip = new Gpl162xx(image);
        Load(chip, Program, program);
        // r3 = [Blanks]; r3 += 1; [Blanks] = r3; r3 = 1; [0x7063] = r3; reti
        Load(chip, BlankHandler, [0x9711, (ushort)Blanks, 0x0641, 0xd713, (ushort)Blanks, 0x970b, 1, 0xd713, 0x7063, 0x9a98]);
        // The same for DMA channel 0, which 0x7abf acknowledges.
        Load(chip, DmaHandler,
            [0x9711, (ushort)DmaInterrupts, 0x0641, 0xd713, (ushort)DmaInterrupts, 0x970b, 1, 0xd713, 0x7abf, 0x9a98]);
        Load(chip, 0x6ff6, [0xfe80, (ushort)DmaHandler]); // IRQ3
        Load(chip, 0x6ffa, [0xfe80, (ushort)BlankHandler]); // IRQ5
        chip.Write(0x7062, 1);
        prepare?.Invoke(chip);
        chip.Cpu.State.Registers[0] = 0x6000;
        chip.Cpu.State.EnableIrq = 1;
        chip.Cpu.PendingCycles = VerticalBlank - cyclesToBlank;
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

    private static void Sweep(ushort[] program, Action<Gpl162xx> check, Action<Gpl162xx>? prepare = null)
    {
        for (int cycles = 1; cycles <= LongestProgram; cycles++)
        {
            Gpl162xx running = Chip(cycles, program, prepare);
            Gpl162xx stepped = Chip(cycles, program, prepare);
            for (int frame = 0; frame < 2; frame++)
            {
                running.RunFrame();
                ulong start = stepped.Frames;
                while (stepped.Frames == start)
                {
                    stepped.StepInstruction();
                }
                Assert.Equal(stepped.CreateDiagnosticState(), running.CreateDiagnosticState());
                Assert.Equal(stepped.Audio, running.Audio);
            }
            // The last blank's handler runs in the next frame.
            for (int step = 0; step < 100 && !(running.Waiting && running.Cpu.State.PendingInterrupts == 0); step++)
            {
                running.StepInstruction();
            }
            Assert.True(running.Waiting, $"The program idles, with the blank {cycles} cycles after its start.");
            Assert.Equal(0u, running.Cpu.State.Irq);
            check(running);
        }
    }

    [Theory]
    [InlineData(0x63, 0)]
    [InlineData(0x50, 262)] // An interlaced picture counts on through its second field.
    public void TheLineCounterFollowsTheFieldAcrossAnInterrupt(ushort control, int nextLine)
    {
        // r1 = [0x7038]; [Result] = r1. The interrupt can move the read across the start of the blank.
        ushort[] program = [0x9311, 0x7038, 0xd311, (ushort)Result, .. Idle];
        Sweep(program, chip => Assert.Contains(chip.Read(Result), new[] { 261, nextLine }),
            chip => chip.Write(0x707f, control));
    }

    [Theory]
    [InlineData(0x63, 1)]
    [InlineData(0xe9, 1)]
    [InlineData(0xd9, 2)] // Interlaced: only the first field has a line zero.
    public void FirmwareCanWaitForLineZeroToBeginAndEnd(ushort control, int frames)
    {
        // Wait while the counter is nonzero, then while it is zero, and record the next line.
        ushort[] program =
        [
            0x9311, 0x7038, 0x4240, 0x4e44, 0x9311, 0x7038, 0x4240, 0x5e44,
            0xd311, (ushort)Result, .. Idle
        ];
        Gpl162xx chip = Chip(100, program, null);
        chip.Write(0x707f, control);
        Assert.Equal(261, chip.Read(0x7038));
        Assert.Equal(261, chip.Peek(0x7038));
        for (int frame = 0; frame < frames; frame++)
        {
            Assert.Equal(0, chip.Read(Result));
            chip.RunFrame();
        }
        Assert.Equal(1, chip.Read(Result));
    }

    /// <summary>
    /// Firmware swaps its pictures at one of the two blanks of an interlaced one, unless the
    /// counter is above 256 and at most 349, and at every blank of other pictures.
    /// </summary>
    [Theory]
    [InlineData(0x40, false)]
    [InlineData(0x70, false)]
    [InlineData(0x50, true)]
    public void TheLineCounterTellsTheBlanksOfAnInterlacedPictureApart(ushort control, bool interlaced)
    {
        Gpl162xx chip = Chip(100, Idle, null);
        chip.Write(0x707f, control);
        for (int blank = 1; blank <= 4; blank++)
        {
            while (chip.VerticalBlanks < blank)
            {
                chip.StepInstruction();
            }
            bool swaps = chip.Read(0x7038) is <= 0x100 or > 0x15d;
            Assert.Equal(!interlaced || blank % 2 == 0, swaps);
        }
    }

    [Fact]
    public void EveryInterruptEndsOneWait()
    {
        // loop: WAIT; r2 = [Passes]; r2 += 1; [Passes] = r2; jmp loop
        ushort[] program =
            [0x9309, 0x5005, 0xd311, 0x780c, 0x9511, (ushort)Passes, 0x0441, 0xd512, (ushort)Passes, 0xee4a];

        Sweep(program, chip =>
        {
            Assert.Equal(4, chip.VerticalBlanks);
            Assert.Equal(4, chip.Read(Blanks));
            // The first blank may come before or during the WAIT instead of ending it.
            Assert.InRange(chip.Read(Passes), 3, 4);
        });
    }

    [Fact]
    public void InterruptsStayOutOfACriticalSectionAndAreNotLost()
    {
        // int off; r2 = [Blanks]; r2 += 1; [Blanks] = r2; int irq
        ushort[] program = [0xf140, 0x9511, (ushort)Blanks, 0x0441, 0xd512, (ushort)Blanks, 0xf141, .. Idle];

        Sweep(program, chip => Assert.Equal(chip.VerticalBlanks + 1, chip.Read(Blanks)));
    }

    [Fact]
    public void TheClocksSchedulerInterruptsOnceATick()
    {
        const uint ticks = 0x104;
        const uint handler = 0x3300;
        const int period = 46_875; // 2048 Hz
        const int firstTick = 35 * period;

        for (int cycles = 1; cycles <= LongestProgram; cycles++)
        {
            Gpl162xx running = Prepare(cycles);
            Gpl162xx stepped = Prepare(cycles);
            running.RunFrame();
            while (stepped.Frames == 0)
            {
                stepped.StepInstruction();
            }
            Assert.Equal(stepped.CreateDiagnosticState(), running.CreateDiagnosticState());
            Assert.Equal(1, running.Read(Passes));
            Assert.Equal(((running.Cpu.PendingCycles - firstTick) / period) + 1, running.Read(ticks));
        }

        static Gpl162xx Prepare(int cyclesToTick)
        {
            // int off; r2 = [Passes]; r2 += 1; [Passes] = r2; int irq
            Gpl162xx chip = Chip(cyclesToTick, program: [0xf140, 0x9511, (ushort)Passes, 0x0441, 0xd512, (ushort)Passes, 0xf141, .. Idle], null);
            // r3 = [ticks]; r3 += 1; [ticks] = r3; r3 = 0x0100; [0x7935] = r3; reti
            Load(chip, handler, [0x9711, (ushort)ticks, 0x0641, 0xd713, (ushort)ticks, 0x970b, 0x0100, 0xd713, 0x7935, 0x9a98]);
            Load(chip, 0x6ffc, [0xfe80, (ushort)handler]); // IRQ6
            chip.Cpu.PendingCycles = firstTick - cyclesToTick;
            chip.Write(0x7934, 0x8107);
            chip.Write(0x7936, 0x0100);
            return chip;
        }
    }

    [Fact]
    public void AnInterruptIsTakenOnceWhenItsSourceIsEnabledAroundItsEdge()
    {
        // r1 = 1; [0x7062] = r1
        ushort[] program = [0x9309, 1, 0xd311, 0x7062, .. Idle];

        Sweep(program, chip => Assert.Equal(chip.VerticalBlanks, chip.Read(Blanks)), chip => chip.Write(0x7062, 0));
    }

    [Fact]
    public void TheFrameEndFlagGoesWithTheBlankWithoutBeingAcknowledged()
    {
        // set: r3 = [0x7063]; r3 &= 0x0800; je set; clear: r3 = [0x7063]; r3 &= 0x0800; jne clear;
        // r2 = [Passes]; r2 += 1; [Passes] = r2. The handler acknowledges only the interrupt.
        ushort[] program =
        [
            0x9711, 0x7063, 0xb70b, 0x0800, 0x5e45, 0x9711, 0x7063, 0xb70b, 0x0800, 0x4e45,
            0x9511, (ushort)Passes, 0x0441, 0xd512, (ushort)Passes, .. Idle
        ];

        Sweep(program, chip =>
        {
            Assert.Equal(1, chip.Read(Passes));
            Assert.Equal(chip.VerticalBlanks, chip.Read(Blanks));
        });
    }

    [Fact]
    public void ADmaTransferCompletingAtTheEdgeKeepsBothInterrupts()
    {
        // r1 = 0x0101; [0x7a80] = r1; r1 = 4; [0x7a83] = r1
        ushort[] program = [0x9309, 0x0101, 0xd311, 0x7a80, 0x9309, 4, 0xd311, 0x7a83, .. Idle];

        Sweep(program, chip =>
        {
            Assert.Equal(chip.VerticalBlanks, chip.Read(Blanks));
            Assert.Equal(1, chip.Read(DmaInterrupts));
            Assert.Equal(0x1234, chip.Read(0x1103));
        }, chip =>
        {
            chip.Write(0x1003, 0x1234);
            chip.Write(0x7a81, 0x1000);
            chip.Write(0x7a82, 0x1100);
        });
    }

    [Fact]
    public void ATransferWithoutItsInterruptAfterOneWithItRaisesNone()
    {
        // r1 = 0x0101; [0x7a80] = r1; r1 = 4; [0x7a83] = r1; r1 = 1; [0x7a80] = r1; r1 = 4; [0x7a83] = r1
        ushort[] program =
        [
            0x9309, 0x0101, 0xd311, 0x7a80, 0x9309, 4, 0xd311, 0x7a83,
            0x9309, 0x0001, 0xd311, 0x7a80, 0x9309, 4, 0xd311, 0x7a83, .. Idle
        ];

        Sweep(program, chip =>
        {
            Assert.Equal(chip.VerticalBlanks, chip.Read(Blanks));
            Assert.Equal(1, chip.Read(DmaInterrupts));
            Assert.Equal(1, chip.Read(0x7abf));
        }, chip => chip.Write(0x7a82, 0x1100));
    }

    [Fact]
    public void AChannelStartedAtTheEdgeSoundsAndItsStatusReadsBack()
    {
        // r1 = 2; [0x7ba0] = r1; r2 = [0x7baf]; [Result] = r2
        ushort[] program = [0x9309, 2, 0xd311, 0x7ba0, 0x9511, 0x7baf, 0xd512, (ushort)Result, .. Idle];

        Sweep(program, chip =>
        {
            Assert.Equal(chip.VerticalBlanks, chip.Read(Blanks));
            Assert.Equal(2, chip.Read(Result));
            Assert.Equal(2, chip.Read(0x7baf));
        }, chip =>
        {
            for (uint word = 0; word < 8; word++)
            {
                chip.Write(0x2000 + word, (ushort)(word < 4 ? 0xc000 : 0x4000));
            }
            chip.Write(0x2008, 0xffff);
            Load(chip, 0x7d10, [0x2000, 0x6000, 0x2000, 0x407f]);
            chip.Write(0x7d15, 0x007f);
            chip.Write(0x7f14, 0x4000);
            chip.Write(0x7b81, 0x7f);
            chip.Write(0x7b8d, 0x0088);
            chip.Write(0x7bb5, 0xffff);
        });
    }
}
