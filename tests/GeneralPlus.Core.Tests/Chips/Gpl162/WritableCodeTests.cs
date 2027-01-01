// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

/// <summary>
/// RunFrame decodes code into blocks although firmware can overwrite it;
/// StepInstruction fetches every instruction. Both must end in the same state.
/// </summary>
public sealed class WritableCodeTests
{
    private const uint External = 0x120000;
    private const uint Handler = External + 0x100;
    private const uint Internal = 0x0200;
    // Where devices that start from a ROM show its first words.
    private const uint RomMirror = 0x9000;
    private const uint Window = 0x210000;
    private const uint BankSwitch = 0x7810;

    // Counts in [0x101] and stores r3, an immediate, to [0x102].
    private static readonly ushort[] StoresOne =
        [0x9511, 0x0101, 0x0441, 0xd512, 0x0101, 0x970b, 0x0001, 0xd713, 0x0102, 0xee4a];

    private static Gpl162xx Chip(uint start, params ushort[] program)
    {
        var image = new byte[528];
        "PGandnandn"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x300);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(24), 1);
        var chip = new Gpl162xx(image);
        Load(chip, start, program);
        chip.Cpu.DataSegment = (ushort)(External >> 16);
        chip.Cpu.SetProgramCounter(start);
        return chip;
    }

    private static void Load(Gpl162xx chip, uint address, ushort[] words)
    {
        foreach (ushort word in words)
        {
            chip.Write(address++, word);
        }
    }

    private static void AssertSameExecution(Gpl162xx blocks, Gpl162xx stepped, int frames = 2)
    {
        for (int frame = 0; frame < frames; frame++)
        {
            blocks.RunFrame();
            ulong start = stepped.Frames;
            while (stepped.Frames == start)
            {
                stepped.StepInstruction();
            }
            Assert.Equal(stepped.CreateDiagnosticState(), blocks.CreateDiagnosticState());
        }
    }

    /// <summary>Code that rewrites the immediate two instructions ahead of itself, within one block.</summary>
    [Theory]
    [InlineData(External, 0xd4e1)] // ds:[r1] = r2
    [InlineData(Internal, 0xd4c1)] // [r1] = r2
    [InlineData(RomMirror, 0xd4c1)]
    public void AnInstructionOverwrittenJustBeforeItRunsTakesEffect(uint start, int store)
    {
        // r2 = [0x101]; r2 += 1; [0x101] = r2; r1 = &immediate; store; r3 = immediate; [0x102] = r3; jmp
        ushort immediate = (ushort)(start + 9);
        ushort[] program =
        [
            0x9511, 0x0101, 0x0441, 0xd512, 0x0101,
            0x9309, immediate, (ushort)store, 0x970b, 0x0000, 0xd713, 0x0102, 0xee4d
        ];
        Gpl162xx blocks = Chip(start, program);

        AssertSameExecution(blocks, Chip(start, program));

        Assert.True(blocks.Read(0x0102) > 100);
        Assert.InRange(blocks.Read(0x0101) - blocks.Read(0x0102), 0, 1);
    }

    /// <summary>A board whose program runs from internal RAM keeps its variables among the code.</summary>
    [Fact]
    public void AProgramInRamChangesItself()
    {
        const uint start = 0x3000;
        // pass: r2 = [count]; r2 += 1; [count] = r2; r1 = &immediate; [r1] = r2; r3 = immediate; [0x102] = r3; jmp pass; count
        ushort[] program =
        [
            0x9511, 0x300d, 0x0441, 0xd512, 0x300d,
            0x9309, 0x3009, 0xd4c1, 0x970b, 0x0000, 0xd713, 0x0102, 0xee4d, 0x0000
        ];
        Gpl162xx blocks = LcdBoard();
        AssertSameExecution(blocks, LcdBoard());

        Assert.True(blocks.Read(0x0102) > 100);
        Assert.InRange(blocks.Read(0x300d) - blocks.Read(0x0102), 0, 1);

        Gpl162xx LcdBoard()
        {
            Gpl162xx chip = Chip(start, program);
            chip.ConnectLcd();
            return chip;
        }
    }

    /// <summary>Forgets a few blocks as well as more than are listed one by one.</summary>
    [Theory]
    [InlineData(8)]
    [InlineData(5000)]
    public void AChangeReachesEveryBlockDecodedSinceTheLast(int others)
    {
        // As above, with many int off before the immediate. No block takes those, so each is remembered on its own.
        ushort immediate = (ushort)(others + 9);
        ushort[] program =
        [
            0x9511, 0x0101, 0x0441, 0xd512, 0x0101, 0x9309, immediate, 0xd4e1,
            .. Enumerable.Repeat((ushort)0xf140, others),
            0x970b, 0x0000, 0xd713, 0x0102, unchecked((ushort)(0xfe80 | (External >> 16))), unchecked((ushort)External)
        ];
        Gpl162xx blocks = Chip(External, program);

        AssertSameExecution(blocks, Chip(External, program));

        Assert.True(blocks.Read(0x0102) > 10);
        Assert.InRange(blocks.Read(0x0101) - blocks.Read(0x0102), 0, 1);
    }

    [Theory]
    [InlineData(External)]
    [InlineData(Internal)]
    [InlineData(RomMirror)]
    public void DmaOverDecodedCodeTakesEffect(uint start)
    {
        Gpl162xx blocks = Chip(start, StoresOne);
        Gpl162xx stepped = Chip(start, StoresOne);
        AssertSameExecution(blocks, stepped);
        Assert.Equal(1, blocks.Read(0x0102));

        ushort[] storesTwo = [.. StoresOne];
        storesTwo[6] = 2;
        foreach (Gpl162xx chip in new[] { blocks, stepped })
        {
            Load(chip, 0x130000, storesTwo);
            chip.Write(0x7a81, 0x0000);
            chip.Write(0x7a84, 0x0013);
            chip.Write(0x7a82, unchecked((ushort)start));
            chip.Write(0x7a85, (ushort)(start >> 16));
            chip.Write(0x7a80, 0x0001);
            chip.Write(0x7a83, (ushort)storesTwo.Length);
        }
        Assert.Equal(2, blocks.Read(start + 6));

        AssertSameExecution(blocks, stepped);
        Assert.Equal(2, blocks.Read(0x0102));
    }

    /// <summary>
    /// A blank picture drawn over the program's last word only, its first word only, or all of it.
    /// </summary>
    [Theory]
    [InlineData(External + 9)]
    [InlineData(External - (320 * 240) + 1)]
    [InlineData(External - 1000)]
    public void AFrameBufferDrawnOverDecodedCodeTakesEffect(uint buffer)
    {
        Gpl162xx blocks = Chip(External, StoresOne);
        Gpl162xx stepped = Chip(External, StoresOne);
        AssertSameExecution(blocks, stepped);

        foreach (Gpl162xx chip in new[] { blocks, stepped })
        {
            chip.Write(0x707f, 0xc3);
            chip.Write(0x707a, (ushort)buffer);
            chip.Write(0x707b, (ushort)(buffer >> 16));
            chip.Write(0x707c, 1);
            // Back to the start of the decoded block, wherever the frame ended.
            chip.Cpu.SetProgramCounter(External);
        }

        AssertSameExecution(blocks, stepped);
    }

    /// <summary>A skipped loop counts in the immediate of an instruction the interrupt handler runs.</summary>
    [Theory]
    [InlineData(Handler)]
    [InlineData(Internal)]
    [InlineData(RomMirror)]
    public void ACounterInsideDecodedCodeTakesEffect(uint handlerStart)
    {
        // int irq; r1 = &counter; count: r2 = ds:[r1]; r2 += 1; ds:[r1] = r2; jmp count
        ushort[] program = [0xf141, 0x9309, unchecked((ushort)(handlerStart + 1)), 0x94e1, 0x0441, 0xd4e1, 0xee44];
        // r3 = counter; [0x103] = r3; r3 = 1; [0x7063] = r3; reti
        ushort[] handler = [0x970b, 0x0000, 0xd713, 0x0103, 0x970b, 0x0001, 0xd713, 0x7063, 0x9a98];
        Gpl162xx[] chips = [Chip(External, program), Chip(External, program)];
        foreach (Gpl162xx chip in chips)
        {
            chip.Cpu.DataSegment = (ushort)(handlerStart >> 16);
            Load(chip, handlerStart, handler);
            Load(chip, 0x6ffa, [(ushort)(0xfe80 | (handlerStart >> 16)), unchecked((ushort)handlerStart)]);
            chip.Write(0x7062, 1);
        }

        AssertSameExecution(chips[0], chips[1], frames: 3);

        Assert.NotEqual(0, chips[0].Read(0x0103));
        Assert.True(chips[0].SkippedLoopInstructions > chips[0].Instructions / 2);
    }

    [Theory]
    [InlineData(External)]
    [InlineData(Internal)]
    [InlineData(RomMirror)]
    public void ARestoredCheckpointReplacesDecodedCode(uint start)
    {
        Gpl162xx blocks = Chip(start, StoresOne);
        blocks.RunFrame();
        ushort[] storesTwo = [.. StoresOne];
        storesTwo[6] = 2;
        Gpl162xx other = Chip(start, storesTwo);
        other.RunFrame();

        Assert.True(blocks.TryRestoreCheckpoint(other.CreateCheckpoint(), out string? error), error);
        blocks.Write(0x0102, 0);
        other.Write(0x0102, 0);

        AssertSameExecution(blocks, other);
        Assert.Equal(2, blocks.Read(0x0102));
    }

    /// <summary>
    /// External code calls a routine in internal RAM and changes its immediate for the next call.
    /// </summary>
    [Fact]
    public void ARoutineInInternalRamChangedBetweenCallsTakesEffect()
    {
        // sp = 0x6000; again: r1 = &immediate; r2 = [r1]; r2 += 1; [r1] = r2; call routine; jmp again
        ushort[] program = [0x9108, 0x6000, 0x9309, (ushort)(Internal + 1), 0x94c1, 0x0441, 0xd4c1, 0xf040, (ushort)Internal, 0xee48];
        // r3 = immediate; [0x102] = r3; retf
        ushort[] routine = [0x970b, 0x0000, 0xd713, 0x0102, 0x9a90];
        Gpl162xx[] chips = [Chip(External, program), Chip(External, program)];
        foreach (Gpl162xx chip in chips)
        {
            Load(chip, Internal, routine);
        }

        AssertSameExecution(chips[0], chips[1]);

        Assert.True(chips[0].Read(0x0102) > 100);
        Assert.InRange(chips[0].Read(Internal + 1) - chips[0].Read(0x0102), 0, 1);
    }

    /// <summary>Code in the bank window that switches the bank continues in the other bank's code.</summary>
    [Fact]
    public void CodeThatSwitchesItsOwnBankContinuesInTheOtherOne()
    {
        Gpl162xx blocks = Banked(SwitchTo(2, 1), SwitchTo(1, 2));

        AssertSameExecution(blocks, Banked(SwitchTo(2, 1), SwitchTo(1, 2)));

        Assert.Equal(1, blocks.Read(0x0111));
        Assert.Equal(2, blocks.Read(0x0112));

        // r1 = bank; [0x7810] = r1; r3 = value; [0x110 + value] = r3; jmp
        static ushort[] SwitchTo(ushort bank, ushort value) =>
            [0x9309, bank, 0xd311, 0x7810, 0x970b, value, 0xd713, (ushort)(0x0110 + value), 0xee49];
    }

    /// <summary>A recording cannot prove anything about a loop fetched through a switched bank, and would slow it down.</summary>
    [Fact]
    public void ALoopInASwitchedBankIsNotRecorded()
    {
        Gpl162xx chip = Banked(StoresOne, StoresOne);
        chip.RunFrame();
        Assert.NotEqual(0ul, chip.LoopRecordings.Recordings);

        chip.Write(BankSwitch, 2);
        ulong before = chip.LoopRecordings.Recordings;
        chip.RunFrame();
        Assert.Equal(before, chip.LoopRecordings.Recordings);
    }

    [Fact]
    public void BanksWithoutMemoryNeedNoCacheOfTheirOwn()
    {
        Gpl162xx chip = Banked(StoresOne, StoresOne);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (ushort bank = 0; bank < 64; bank++)
        {
            chip.Write(BankSwitch, bank);
        }
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 8 * 1024 * 1024);
    }

    /// <summary>Each bank keeps its decoded code, and a write to one of them is seen although another is shown.</summary>
    [Fact]
    public void CodeInABankChangedWhileAnotherIsShownTakesEffect()
    {
        ushort[] storesThree = [.. StoresOne];
        storesThree[6] = 3;
        Gpl162xx blocks = Banked(StoresOne, storesThree);
        Gpl162xx stepped = Banked(StoresOne, storesThree);
        AssertSameExecution(blocks, stepped);
        Assert.Equal(1, blocks.Read(0x0102));

        foreach (Gpl162xx chip in new[] { blocks, stepped })
        {
            chip.Write(BankSwitch, 2);
        }
        AssertSameExecution(blocks, stepped);
        Assert.Equal(3, blocks.Read(0x0102));

        foreach (Gpl162xx chip in new[] { blocks, stepped })
        {
            // The same address in bank 0 is another word of memory, so nothing changes in bank 1.
            chip.Write(BankSwitch, 0);
            chip.Write(Window + 6, 0x7777);
            chip.Write(BankSwitch, 1);
            chip.Write(Window + 6, 5);
        }
        AssertSameExecution(blocks, stepped);
        Assert.Equal(5, blocks.Read(0x0102));
    }

    private static Gpl162xx Banked(ushort[] first, ushort[] second)
    {
        Gpl162xx chip = Chip(External, StoresOne);
        chip.Write(BankSwitch, 2);
        Load(chip, Window, second);
        chip.Write(BankSwitch, 1);
        Load(chip, Window, first);
        chip.Cpu.SetProgramCounter(Window);
        return chip;
    }
}
