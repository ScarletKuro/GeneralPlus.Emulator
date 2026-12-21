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
    private static Gpl16238B IdleChip(bool high)
    {
        var image = new byte[528];
        "PGandnandn"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x300);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(24), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(64), 0xee41);
        var chip = new Gpl16238B(image);
        SetPin(chip, high);
        chip.RunFrame();
        return chip;
    }

    private static void SetPin(Gpl16238B chip, bool high)
    {
        chip.Buttons[1] = high ? Pin : (ushort)0;
    }

    private static bool PendingAfter(Gpl16238B chip, bool high)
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
