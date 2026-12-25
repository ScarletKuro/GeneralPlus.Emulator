// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

public sealed class LifecycleTests
{
    private const uint VideoRamBank = 0x707e;
    // The high words of the DMA lengths: a random one exceeds the address space.
    private static readonly uint[] DmaLengths = [0x7a86, 0x7a8e, 0x7a96, 0x7a9e];
    private const uint WaitControl = 0x780c;

    private static Gpl162xx Chip()
    {
        var image = new byte[528];
        "PGandnandn"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x300);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(24), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(64), 0xee41); // jump to self
        return new Gpl162xx(image);
    }

    private static Gpl162xx NoisyChip(int seed)
    {
        Gpl162xx chip = Chip();
        for (ushort bank = 0; bank < 4; bank++)
        {
            chip.Write(VideoRamBank, bank);
            RegisterNoise.Write(chip.Write, seed + bank, 0x7100, 0x77ff);
        }
        int accepted = RegisterNoise.Write(chip.Write, seed, 0x7000, 0x7fff, [WaitControl, .. DmaLengths]);
        Assert.True(accepted > 0x1000);
        chip.RunFrame();
        chip.Write(0x130000, 0x1234);
        return chip;
    }

    private static void AssertSameFuture(Gpl162xx expected, Gpl162xx actual)
    {
        Assert.Equal(expected.CreateCheckpoint(), actual.CreateCheckpoint());
        for (int frame = 0; frame < 2; frame++)
        {
            expected.RunFrame();
            actual.RunFrame();
            Assert.Equal(expected.CreateCheckpoint(), actual.CreateCheckpoint());
            Assert.Equal(expected.Pixels, actual.Pixels);
            Assert.Equal(expected.Audio, actual.Audio);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void ResetLeavesNothingOfThePreviousRun(int seed)
    {
        Gpl162xx chip = NoisyChip(seed);
        Assert.NotEqual(Chip().CreateCheckpoint(), chip.CreateCheckpoint());

        chip.Reset();

        AssertSameFuture(Chip(), chip);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void ACheckpointReplacesEverythingInARunningMachine(int seed)
    {
        Gpl162xx source = NoisyChip(seed);
        Gpl162xx restored = NoisyChip(seed + 100);

        Assert.True(restored.TryRestoreCheckpoint(source.CreateCheckpoint(), out string? error), error);

        AssertSameFuture(source, restored);
    }

    [Fact]
    public void InspectionShowsTheBankTheCpuReads()
    {
        Gpl162xx chip = NoisyChip(1);
        for (ushort bank = 0; bank < 4; bank++)
        {
            chip.Write(VideoRamBank, bank);
            for (uint address = 0x7100; address < 0x7800; address++)
            {
                Assert.Equal(chip.Read(address), chip.Peek(address));
            }
        }
    }

    /// <summary>A time reported before the machine's clock was set back would hide input until it comes again.</summary>
    [Fact]
    public void ResetAndRestoreForgetHowLongInputsRest()
    {
        Gpl162xx machine = Chip();
        byte[] checkpoint = machine.CreateCheckpoint();
        machine.InputsRestUntil = ulong.MaxValue;
        machine.Reset();
        Assert.Equal(0ul, machine.InputsRestUntil);

        machine.InputsRestUntil = ulong.MaxValue;
        Assert.True(machine.TryRestoreCheckpoint(checkpoint, out string? error), error);
        Assert.Equal(0ul, machine.InputsRestUntil);
    }
}
