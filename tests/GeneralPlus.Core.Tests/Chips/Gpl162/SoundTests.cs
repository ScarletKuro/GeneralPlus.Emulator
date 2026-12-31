// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Cpu;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

public sealed class SoundTests
{
    private const uint Fiq = 1u << UnspCpu.FiqLine;

    private static uint Irq(int line) => 1u << (UnspCpu.Irq0Line + line);

    /// <summary>A chip whose program jumps to itself, with interrupts masked.</summary>
    private static Gpl162xx IdleChip()
    {
        var image = new byte[528];
        "PGandnandn"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x300);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(24), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(64), 0xee41);
        return new Gpl162xx(image);
    }

    /// <summary>Clock the DACs at 8 kHz: 3000 counts of the halved system clock, and a sample every second overflow.</summary>
    private static void StartDacClock(Gpl162xx chip)
    {
        chip.Write(0x78e2, 0xf448);
        chip.Write(0x78e0, 0x2060);
    }

    /// <summary>Runs until an interrupt line is raised, and returns the elapsed cycles.</summary>
    private static ulong RunUntilInterrupt(Gpl162xx chip, ulong limit)
    {
        ulong start = chip.Cycles;
        while (chip.Cpu.State.PendingInterrupts == 0)
        {
            Assert.True(chip.Cycles - start < limit, "No interrupt was raised in time.");
            chip.StepInstruction();
        }
        return chip.Cycles - start;
    }

    private static void FillFifo(Gpl162xx chip)
    {
        for (ushort sample = 1; sample <= 16; sample++)
        {
            chip.Write(0x78f1, sample);
        }
    }

    /// <summary>Samples waiting in DAC A, whose status count reads 15 when it is full.</summary>
    private static int QueuedSamples(Gpl162xx chip)
    {
        ushort status = chip.Read(0x78f2);
        return (status & 0x8000) != 0 ? 16 : status & 15;
    }

    private static void RunFor(Gpl162xx chip, ulong cycles)
    {
        ulong end = chip.Cycles + cycles;
        while (chip.Cycles < end)
        {
            chip.StepInstruction();
        }
    }

    // Firmware that starts up with the output off waits for the flag to set, then switches it on and waits for it to clear.
    [Theory]
    [InlineData(0x0000, 0x0100)]
    [InlineData(0xb800, 0)]
    [InlineData(0x1000, 0)]
    public void TheOutputShowsWhetherItIsCharged(int control, int flag)
    {
        Gpl162xx chip = IdleChip();
        chip.Write(0x78f0, 0xb800);
        chip.Write(0x78fb, 0x002a);
        chip.Write(0x78f0, (ushort)control);
        Assert.Equal(flag | 0x002a, chip.Read(0x78fb));
    }

    private static void ProgramBlock(Gpl162xx chip, ushort source, ushort length)
    {
        chip.Write(0x7a89, source);
        chip.Write(0x7a8c, 0);
        chip.Write(0x7a8d, 0);
        chip.Write(0x7a8e, 0);
        chip.Write(0x7a8a, 0x78f1);
        chip.Write(0x7a8b, length);
    }

    [Fact]
    public void EveryFrameProducesItsShareOfSamples()
    {
        var chip = IdleChip();
        for (int frame = 0; frame < 3; frame++)
        {
            chip.RunFrame();
            Assert.InRange(chip.Audio.Count, 2 * 1599, 2 * 1601);
        }
    }

    [Fact]
    public void DmaStreamPlaysBothQueuedBlocksAtTheTimerRateAndInterruptsAfterEach()
    {
        const int words = 100;
        var chip = IdleChip();
        for (uint i = 0; i < 2 * words; i++)
        {
            chip.Write(0x1000 + i, (ushort)(1 + i));
        }
        StartDacClock(chip);
        chip.Write(0x78f0, 0x3800);
        chip.Write(0x7abe, 0x10);
        ProgramBlock(chip, 0x1000, words);
        ProgramBlock(chip, 0x1000 + words, words);
        Assert.Equal(8, chip.Read(0x7a88) & 8);
        chip.Write(0x7a88, 0x0200);
        chip.Write(0x7a88, 0xc54d);

        // A block ends when its last word enters the 16-word FIFO; 12000 cycles a sample.
        ulong first = RunUntilInterrupt(chip, 2_000_000);
        Assert.InRange(first, (words - 17) * 12000u, words * 12000u);
        Assert.Equal(Irq(3), chip.Cpu.State.PendingInterrupts);
        Assert.Equal(4, chip.Read(0x78a0));
        Assert.Equal(2, chip.Read(0x7abf));
        Assert.Equal(0, chip.Read(0x7a88) & 8);
        chip.Write(0x7abf, 2);
        Assert.Equal(0u, chip.Cpu.State.PendingInterrupts);

        ulong second = RunUntilInterrupt(chip, 2_000_000);
        Assert.InRange(second, (words - 1) * 12000u, (words + 1) * 12000u);
        Assert.Equal(0, chip.Read(0x7a88) & 1);

        chip.RunFrame();
        short[] heard = chip.Audio.Where((_, index) => index % 2 == 0).ToArray();
        Assert.Equal(2 * words, heard.Max());
        Assert.Equal(heard, chip.Audio.Where((_, index) => index % 2 == 1));
        int[] steps = heard.Zip(heard.Skip(1), (before, after) => after - before).ToArray();
        Assert.All(steps, step => Assert.InRange(step, 0, 1));
        // The FIFO has run dry: the last word is held and the underrun flagged.
        Assert.Equal(2 * words, heard[^1]);
        Assert.Equal(0x4000, chip.Read(0x78f2));
    }

    [Fact]
    public void ABlockQueuedWhileAnotherPlaysFollowsIt()
    {
        var chip = IdleChip();
        for (uint i = 0; i < 40; i++)
        {
            chip.Write(0x1000 + i, 1000);
            chip.Write(0x2000 + i, 2000);
        }
        StartDacClock(chip);
        chip.Write(0x78f0, 0x3800);
        ProgramBlock(chip, 0x1000, 40);
        chip.Write(0x7a88, 0xc54d);
        ProgramBlock(chip, 0x2000, 40);
        chip.RunFrame();
        Assert.Equal(2000, chip.Audio[^1]);
        Assert.Contains((short)1000, chip.Audio);
    }

    [Fact]
    public void SwitchingFromTheTimerToAFixedRateKeepsTheQueuedSamples()
    {
        var chip = IdleChip();
        // A long timer period, partly elapsed when the clock changes.
        chip.Write(0x78e2, 0);
        chip.Write(0x78e0, 0x2060);
        chip.Write(0x78f0, 0x2800);
        FillFifo(chip);
        RunFor(chip, 100_000);
        Assert.Equal(16, QueuedSamples(chip));

        chip.Write(0x78f0, 0x2c01);
        // 48 kHz: a sample every 2000 cycles.
        RunFor(chip, 4 * 2000);

        Assert.InRange(QueuedSamples(chip), 11, 13);
        Assert.InRange(chip.Audio[^2], 3, 5);
    }

    [Theory]
    [InlineData(0x78e2, 0xf448)]
    [InlineData(0x78e0, 0x2060)]
    public void ReprogrammingTheDacTimerKeepsTheQueuedSamples(int register, int value)
    {
        var chip = IdleChip();
        // Slow because of the preload, or because of the clock source.
        bool preload = register == 0x78e2;
        chip.Write(0x78e2, (ushort)(preload ? 0 : 0xf448));
        chip.Write(0x78e0, (ushort)(preload ? 0x2060 : 0x2061));
        chip.Write(0x78f0, 0x2800);
        FillFifo(chip);
        RunFor(chip, 200_000);
        int before = QueuedSamples(chip);

        // 8 kHz: a sample every 12000 cycles.
        chip.Write((uint)register, (ushort)value);
        RunFor(chip, 4 * 12000);

        Assert.InRange(before - QueuedSamples(chip), 3, 5);
    }

    [Fact]
    public void AcknowledgingTheDacTimerDoesNotDelayItsSamples()
    {
        var chip = IdleChip();
        StartDacClock(chip);
        chip.Write(0x78f0, 0x2800);
        FillFifo(chip);
        for (int i = 0; i < 16; i++)
        {
            RunFor(chip, 3000);
            chip.Write(0x78e0, 0xa060);
        }
        Assert.InRange(QueuedSamples(chip), 11, 13);
    }

    [Theory]
    [InlineData(0x3800, 0x1234, 0x1234)]
    [InlineData(0x3000, 0x1234, 0x1234 - 0x8000)]
    public void SoftwareSamplesFollowTheSelectedFormat(int control, int word, int expected)
    {
        var chip = IdleChip();
        StartDacClock(chip);
        chip.Write(0x78f0, (ushort)control);
        chip.Write(0x78f1, (ushort)word);
        chip.RunFrame();
        Assert.Equal(expected, chip.Audio[^2]);
        Assert.Equal(expected, chip.Audio[^1]);
    }

    [Fact]
    public void EachEnabledDacDrivesItsOwnSide()
    {
        var chip = IdleChip();
        StartDacClock(chip);
        chip.Write(0x78f0, 0x2800);
        chip.Write(0x78f8, 0x2000);
        chip.Write(0x78f1, 100);
        chip.Write(0x78f9, 200);
        chip.RunFrame();
        Assert.Equal([100, 200], chip.Audio[^2..]);
    }

    [Fact]
    public void RefillingTheFifoEndsTheInterruptWithoutWritingTheControlRegister()
    {
        var chip = IdleChip();
        StartDacClock(chip);
        chip.Write(0x78f2, 0x0020);
        chip.Write(0x78f0, 0x6800);
        RunUntilInterrupt(chip, 200_000);
        chip.Write(0x78f1, 1);
        Assert.Equal(Irq(0), chip.Cpu.State.PendingInterrupts);
        chip.Write(0x78f1, 2);
        Assert.Equal(0u, chip.Cpu.State.PendingInterrupts);
        Assert.Equal(0, chip.Read(0x78a0));
        RunUntilInterrupt(chip, 200_000);
        Assert.Equal(Irq(0), chip.Cpu.State.PendingInterrupts);
    }

    [Fact]
    public void WritingTheFlagClearsTheFifoInterrupt()
    {
        var chip = IdleChip();
        StartDacClock(chip);
        chip.Write(0x78f2, 0x0040);
        for (ushort i = 0; i < 8; i++)
        {
            chip.Write(0x78f1, i);
        }
        Assert.Equal(0x0048, chip.Read(0x78f2));
        chip.Write(0x78f0, 0x6800);
        ulong elapsed = RunUntilInterrupt(chip, 200_000);
        Assert.InRange(elapsed, 4 * 12000u, 6 * 12000u);
        Assert.Equal(Irq(0), chip.Cpu.State.PendingInterrupts);
        Assert.Equal(0x10, chip.Read(0x78a0));
        chip.Write(0x78f0, 0xe800);
        Assert.Equal(0u, chip.Cpu.State.PendingInterrupts);
        chip.Write(0x78f2, 0x0100);
        Assert.Equal(0, chip.Read(0x78f2));
    }

    [Theory]
    [InlineData(0, 4)]
    [InlineData(4, -1)]
    public void BeatInterruptGoesToTheLineItsPrioritySelects(int priority, int line)
    {
        var chip = IdleChip();
        chip.Write(0x78a6, (ushort)priority);
        chip.Write(0x7b84, 0x0160);
        chip.Write(0x7b85, 0xc001);
        // 0x160 beat units of four 281.25 kHz clocks.
        ulong elapsed = RunUntilInterrupt(chip, 1_000_000);
        Assert.InRange(elapsed, 470_000u, 490_000u);
        Assert.Equal(line < 0 ? Fiq : Irq(line), chip.Cpu.State.PendingInterrupts);
        Assert.Equal(4, chip.Read(0x78a3));
        chip.Write(0x7b85, 0);
        chip.Write(0x7b85, 0xc001);
        Assert.Equal(0u, chip.Cpu.State.PendingInterrupts);
    }

    [Fact]
    public void AVoiceStoppedByItsEnableBitRestartsOnlyOnceItsStopFlagIsCleared()
    {
        var chip = IdleChip();
        chip.Write(0x7c03, 0x407f);
        chip.Write(0x7b80, 1);
        Assert.Equal(1, chip.Read(0x7b8f));
        chip.Write(0x7b80, 0);
        Assert.Equal(1, chip.Read(0x7b8b) & 1);
        chip.Write(0x7b80, 0xffff);
        Assert.Equal(0, chip.Read(0x7b8f) & 1);
        chip.Write(0x7b8b, 1);
        Assert.Equal(1, chip.Read(0x7b8f) & 1);
    }

    [Fact]
    public void DisablingAChannelThatIsAlreadyOffStillSetsItsStopFlag()
    {
        var chip = IdleChip();
        chip.Write(0x7c03, 0x407f);
        Assert.Equal(0, chip.Read(0x7b8b));

        chip.Write(0x7b80, 0);
        Assert.Equal(0xffff, chip.Read(0x7b8b));

        // Enabling waits until the flag is cleared.
        chip.Write(0x7b80, 1);
        Assert.Equal(0, chip.Read(0x7b8f));
        chip.Write(0x7b8b, 1);
        Assert.Equal(1, chip.Read(0x7b8f));
        Assert.Equal(0xfffe, chip.Read(0x7b8b));
    }

    // A looped 16-bit tone in RAM, on channel 1 or its counterpart in the upper bank, 17.
    private static void StartTone(Gpl162xx chip, bool upper)
    {
        for (uint word = 0; word < 8; word++)
        {
            chip.Write(0x2000 + word, (ushort)(word < 4 ? 0xc000 : 0x4000));
        }
        chip.Write(0x2008, 0xffff);
        uint voice = upper ? 0x7d10u : 0x7c10u;
        chip.Write(voice, 0x2000);
        chip.Write(voice + 1, 0x6000);
        chip.Write(voice + 2, 0x2000);
        chip.Write(voice + 3, 0x407f);
        chip.Write(voice + 5, 0x007f);
        chip.Write(voice + 0x204, 0x4000);
        uint controls = upper ? 0x7ba0u : 0x7b80u;
        chip.Write(0x7b81, 0x7f);
        chip.Write(0x7b8d, 0x0088);
        chip.Write(controls + 0x15, 0xffff);
        chip.Write(controls, 2);
    }

    [Fact]
    public void ChannelsSixteenToThirtyOneSoundLikeTheFirstSixteen()
    {
        Gpl162xx lower = IdleChip();
        Gpl162xx upper = IdleChip();
        StartTone(lower, upper: false);
        StartTone(upper, upper: true);

        lower.RunFrame();
        upper.RunFrame();

        Assert.Equal(2, upper.Read(0x7baf));
        Assert.Equal(0, upper.Read(0x7b8f));
        Assert.Contains(lower.Audio, sample => sample != 0);
        Assert.Equal(lower.Audio, upper.Audio);

        upper.Write(0x7ba0, 0);
        Assert.Equal(0, upper.Read(0x7baf));
        Assert.Equal(2, upper.Read(0x7bab) & 2);
    }

    [Fact]
    public void AnUpperChannelRaisesTheChannelInterrupt()
    {
        Gpl162xx chip = IdleChip();
        chip.Write(0x7ba2, 2);
        StartTone(chip, upper: true);

        RunUntilInterrupt(chip, 1_000_000);

        Assert.Equal(2, chip.Read(0x7ba3));
    }

    [Fact]
    public void UpperChannelsPlayOnFromACheckpointAndStopInAReleasedOne()
    {
        Gpl162xx source = IdleChip();
        StartTone(source, upper: true);
        source.RunFrame();
        Gpl162xx restored = IdleChip();

        Assert.True(restored.TryRestoreCheckpoint(source.CreateCheckpoint(), out string? error), error);
        source.RunFrame();
        restored.RunFrame();
        Assert.Contains(source.Audio, sample => sample != 0);
        Assert.Equal(source.Audio, restored.Audio);

        byte[] released = source.CreateCheckpoint(Gpl162xx.ReleasedCheckpointVersions[0]);
        Assert.True(restored.TryRestoreCheckpoint(released, out error), error);
        Assert.Equal(0, restored.Read(0x7baf));
        Assert.Equal(0xffff, restored.Read(0x7bab));
        StartTone(restored, upper: true);
        restored.Write(0x7bab, 2);
        Assert.Equal(2, restored.Read(0x7baf));
    }
}
