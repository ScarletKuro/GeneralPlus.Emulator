// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

public sealed class SleepTests
{
    private const uint Dark = 0xff000000;
    private const int SoundControls = 0x7b80;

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
    public void SleepStopsTheClocksOfRunningPeripherals()
    {
        Gpl162xx chip = Chip(sleeps: true);
        chip.Write(0x78c2, 0xff00); // timer A overflows many times a frame
        chip.Write(0x78c0, 0x6060);
        chip.Write(0x78b2, 0x600f); // timebase C at its fastest
        chip.Write(0x78f0, 0x2c01); // DAC A at a fixed rate
        chip.Write(0x78f1, 0x1234);
        chip.Write(0x78f1, 0x2345);
        while (!chip.Sleeping)
        {
            chip.StepInstruction();
        }
        ushort[] entry = PeripheralState(chip);
        Assert.Equal(0, chip.Read(0x78c0) & 0x8000);

        for (int frame = 0; frame < 3; frame++)
        {
            chip.RunFrame();
        }

        Assert.Equal(entry, PeripheralState(chip));
        Assert.All(chip.Audio, sample => Assert.Equal(0, sample));
    }

    // Firmware runs for some cycles before the write that stops the clocks.
    [Fact]
    public void PeripheralsKeepTheTimeThatPassedBeforeSleep()
    {
        Gpl162xx awake = Chip(sleeps: true);
        Gpl162xx asleep = Chip(sleeps: true);
        foreach (Gpl162xx chip in (Gpl162xx[])[awake, asleep])
        {
            chip.Write(0x78c2, 0xff00); // timer A
            chip.Write(0x78c0, 0x6060);
            chip.StepInstruction();
        }
        ushort count = awake.Read(0x78c4);
        Assert.True(count > 0xff00);

        asleep.StepInstruction();

        Assert.True(asleep.Sleeping);
        Assert.InRange(asleep.Read(0x78c4), count, count + asleep.Cycles - awake.Cycles);
    }

    /// <summary>Video, interrupt, timebase, timer and DAC registers, and the sound channels' controls.</summary>
    private static ushort[] PeripheralState(Gpl162xx chip)
    {
        uint[] registers = [0x7063, 0x78a0, 0x78a1, 0x78a3, 0x78b0, 0x78b1, 0x78b2,
            .. Enumerable.Range(0x78c0, 0x30).Select(address => (uint)address), 0x78f0, 0x78f2, 0x78f8, 0x78fa,
            .. Enumerable.Range(SoundControls, 0x40).Select(address => (uint)address)];
        return [.. registers.Select(chip.Read)];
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
