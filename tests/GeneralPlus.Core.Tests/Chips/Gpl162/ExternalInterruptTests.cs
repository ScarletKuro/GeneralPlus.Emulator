// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Cpu;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

public sealed class ExternalInterruptTests
{
    private const uint Irq2 = 1u << (UnspCpu.Irq0Line + 2);
    private const ushort Pin = 0x0100;

    /// <summary>A chip whose program jumps to itself, with IOB8 an input at the given level.</summary>
    private static Gpl162xx IdleChip(bool high)
    {
        var image = new byte[528];
        "PGandnandn"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x300);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(24), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(64), 0xee41);
        var chip = new Gpl162xx(image);
        SetPin(chip, high);
        chip.RunFrame();
        return chip;
    }

    /// <summary>The board sees the program's level on an output and its own on an input.</summary>
    [Fact]
    public void PinsShowTheProgramsOutputsAndTheBoardsInputs()
    {
        Gpl162xx chip = IdleChip(high: true);
        chip.Write(0x786b, 0x80);
        chip.Write(0x786a, 0x80);
        chip.Write(0x7868, 0x80);
        Assert.Equal(0x180, chip.ReadPins(1));
        chip.Write(0x7868, 0x100);
        SetPin(chip, high: false);
        Assert.Equal(0, chip.ReadPins(1));
    }

    private static void SetPin(Gpl162xx chip, bool high)
    {
        chip.Buttons[1] = high ? Pin : (ushort)0;
    }

    private static bool PendingAfter(Gpl162xx chip, bool high)
    {
        SetPin(chip, high);
        chip.RunFrame();
        return (chip.Read(0x78a0) & 1) != 0;
    }

    [Theory]
    [InlineData(0x0001, false)]
    [InlineData(0x0011, true)]
    public void SelectedEdgeRaisesIrq2UntilItsFlagIsCleared(int control, bool rising)
    {
        var chip = IdleChip(high: !rising);
        chip.Write(0x78a8, (ushort)control);
        Assert.False(PendingAfter(chip, !rising));

        Assert.True(PendingAfter(chip, rising));
        Assert.Equal(Irq2, chip.Cpu.State.PendingInterrupts);
        chip.Write(0x78a0, 0);
        Assert.Equal(1, chip.Read(0x78a0) & 1);
        chip.Write(0x78a0, 1);
        Assert.Equal(0, chip.Read(0x78a0) & 1);

        // The way back is the other edge.
        Assert.False(PendingAfter(chip, !rising));
    }

    [Fact]
    public void DisabledInterruptIgnoresEdges()
    {
        var chip = IdleChip(high: true);
        Assert.False(PendingAfter(chip, false));
        SetPin(chip, true);
        chip.RunFrame();
        chip.Write(0x78a8, 1);
        Assert.False(PendingAfter(chip, true));
    }

    /// <summary>A board puts its idle level on the pin after the reset, and the program sees no edge in it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheLevelAtPowerOnIsNoEdge(bool step)
    {
        // r1 = 11h; [78a8] = r1; jmp self
        var image = new byte[528];
        "PGandnandn"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x300);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(24), 1);
        ushort[] program = [0x9309, 0x0011, 0xd319, 0x78a8, 0xee41];
        for (int word = 0; word < program.Length; word++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(64 + (2 * word)), program[word]);
        }
        var chip = new Gpl162xx(image);
        SetPin(chip, high: true);

        while (chip.Frames == 0)
        {
            if (step)
            {
                chip.StepInstruction();
            }
            else
            {
                chip.RunFrame();
            }
        }

        Assert.Equal(0x0011, chip.Read(0x78a8));
        Assert.Equal(0, chip.Read(0x78a0) & 1);
        Assert.False(PendingAfter(chip, high: false));
        Assert.True(PendingAfter(chip, high: true));
    }

    /// <summary>Reporting when the pin changes next must not move the interrupt by a cycle.</summary>
    [Fact]
    public void APinChangeReportedAheadRaisesTheInterruptOnTheSameCycle()
    {
        Assert.Equal(CyclesUntilInterrupt(reported: false), CyclesUntilInterrupt(reported: true));

        static ulong CyclesUntilInterrupt(bool reported)
        {
            Gpl162xx chip = IdleChip(high: false);
            chip.Write(0x78a8, 0x0011);
            ulong change = chip.Cycles + 123_456;
            chip.SampleInputs = time => SetPin(chip, time >= change);
            chip.InputsRestUntil = reported ? change : 0;
            ulong limit = change + (chip.CyclesPerSecond / 10_000);
            while (chip.Cpu.State.PendingInterrupts != Irq2 && chip.Cycles < limit)
            {
                chip.StepInstruction();
            }
            Assert.InRange(chip.Cycles, change, limit - 1);
            return chip.Cycles;
        }
    }

    [Fact]
    public void InputCallbackRunsOnEverySampleTickUntilItRemovesItself()
    {
        var chip = IdleChip(high: true);
        var times = new List<ulong>();
        chip.SampleInputs = time =>
        {
            times.Add(time);
            if (times.Count == 50)
            {
                chip.SampleInputs = null;
            }
        };
        chip.RunFrame();
        Assert.Equal(50, times.Count);
        Assert.All(times.Zip(times.Skip(1)), pair => Assert.Equal(chip.CyclesPerSecond / 48000, pair.Second - pair.First));
    }
}
