// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

public sealed class SleepTests
{
    private const uint Dark = 0xff000000;

    /// <summary>A machine that switches itself off with its first instructions, or keeps running.</summary>
    private static Gpl162xx Chip(bool sleeps)
    {
        var chip = new Gpl162xx(Image(sleeps), CartridgeFormat.Rom);
        chip.Write(0x7062, 1); // vertical blank interrupt
        chip.Cpu.State.EnableIrq = 1;
        return chip;
    }

    private static byte[] Image(bool sleeps)
    {
        var image = new byte[0x20000];
        ushort[] program =
        [
            0x9309, (ushort)(sleeps ? 0xa00a : 0x0001), // r1 = key
            0xd319, 0x780e, // [0x780e] = r1
            0xee41 // jump to self
        ];
        for (int word = 0; word < program.Length; word++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * (0x9000 + word)), program[word]);
        }
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * 0xfff7), 0x9000);
        return image;
    }

    [Fact]
    public void SleepStopsTheCpuEvenForInterruptsWhileTimePasses()
    {
        Gpl162xx chip = Chip(sleeps: true);
        chip.RunFrame();
        Assert.True(chip.Sleeping);
        ulong instructions = chip.Instructions;
        ulong frames = chip.Frames;

        chip.RunFrame();

        Assert.True(chip.Sleeping);
        Assert.Equal(2ul, instructions);
        Assert.Equal(instructions, chip.Instructions);
        Assert.Equal(frames + 1, chip.Frames);
        Assert.Equal(3200, chip.Audio.Count);
        Assert.All(chip.Audio, sample => Assert.Equal(0, sample));
        Assert.All(chip.Pixels, pixel => Assert.Equal(Dark, pixel));
        Assert.Empty(chip.UnmodelledFeatures);
    }

    [Fact]
    public void OnlyTheKeySwitchesOff()
    {
        Gpl162xx chip = Chip(sleeps: false);
        chip.RunFrame();
        Assert.False(chip.Sleeping);
        Assert.True(chip.Instructions > 1000);
    }

    [Fact]
    public void ResetSwitchesTheChipOnAgain()
    {
        Gpl162xx chip = Chip(sleeps: true);
        chip.RunFrame();
        chip.Reset();
        Assert.False(chip.Sleeping);
        Assert.Equal(0ul, chip.Instructions);
        Assert.Equal(new Gpl162xx(Image(sleeps: true), CartridgeFormat.Rom).CreateCheckpoint(), chip.CreateCheckpoint());
    }

    [Fact]
    public void ASleepingMachineResumesAsleepOverARunningOneAndStepsLikeItRuns()
    {
        Gpl162xx original = Chip(sleeps: true);
        original.RunFrame();
        byte[] checkpoint = original.CreateCheckpoint();
        Gpl162xx restored = Chip(sleeps: true);
        restored.StepInstruction();
        Assert.False(restored.Sleeping);

        Assert.True(restored.TryRestoreCheckpoint(checkpoint, out string? error), error);
        Assert.True(restored.Sleeping);
        Assert.All(restored.Pixels, pixel => Assert.Equal(Dark, pixel));

        original.RunFrame();
        while (restored.Cycles < original.Cycles)
        {
            restored.StepInstruction();
        }
        Assert.Equal(original.CreateCheckpoint(), restored.CreateCheckpoint());
    }
}
