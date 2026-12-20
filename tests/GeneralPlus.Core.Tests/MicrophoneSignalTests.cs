// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Storage;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class MicrophoneSignalTests
{
    // At the synthetic 48 MHz system clock Timer F counts SYSCLK itself; a
    // preload of 0xfc18 overflows every 1000 counts: 1000 master ticks.
    private const ulong ConversionTicks = 1000;

    [Fact]
    public void EachConversionSamplesTheSignalAtItsOwnTimeAndReadsReturnThemInOrder()
    {
        Gpl951xx machine = SyntheticMachine.Create();
        var times = new List<ulong>();
        machine.MicrophoneSignal = time =>
        {
            times.Add(time);
            return (short)(time / ConversionTicks % 30000);
        };
        StartConversions(machine);

        machine.RunFrame();

        Assert.True(times.Count > 100);
        Assert.All(times.Zip(times.Skip(1)), pair => Assert.Equal(ConversionTicks, pair.Second - pair.First));
        // The ADC keeps the latest sixteen; reads return them oldest first.
        short newest = (short)(times[^1] / ConversionTicks % 30000);
        // Unsigned data (P_MICADC_Setup bit 12 clear): silence reads 0x8000.
        var reads = Enumerable.Range(0, 16).Select(_ => (short)(machine.Bus.Read(0x79b4) ^ 0x8000)).ToArray();
        Assert.Equal(Enumerable.Range(newest - 15, 16).Select(value => (short)value), reads);
    }

    [Fact]
    public void WithoutASignalReadsReturnTheHeldSample()
    {
        Gpl951xx machine = SyntheticMachine.Create();
        machine.MicrophoneSample = 1234;
        StartConversions(machine);

        machine.RunFrame();

        Assert.Equal(1234 ^ 0x8000, machine.Bus.Read(0x79b4));
    }

    // The microphone hears a linked device's tones and the player's voice together: a
    // held voice input still sounds while a link supplies a signal, and the sum clips.
    [Theory]
    [InlineData(1000, 2000, 3000)]
    [InlineData(0, 30000, 30000)]
    [InlineData(20000, 30000, short.MaxValue)]
    public void TheMicrophoneHearsALinkSignalAndTheHeldSampleTogether(int signal, int held, int expected)
    {
        Gpl951xx machine = SyntheticMachine.Create();
        machine.MicrophoneSignal = _ => (short)signal;
        machine.MicrophoneSample = (short)held;
        StartConversions(machine);

        machine.RunFrame();

        Assert.Equal((short)expected, (short)(machine.Bus.Read(0x79b4) ^ 0x8000));
    }

    [Theory]
    [InlineData(0x64ed, 0x8000)]
    [InlineData(0x74ed, 0x0000)]
    public void SetupBitTwelveSelectsSignedOrUnsignedData(int setup, int silence)
    {
        Gpl951xx machine = SyntheticMachine.Create();
        machine.Bus.Write(0x79b0, (ushort)setup);

        Assert.Equal(silence, machine.Bus.Read(0x79b4));
        machine.MicrophoneSample = -1;
        Assert.Equal(silence == 0 ? 0xffff : 0x7fff, machine.Bus.Read(0x79b4));
    }

    [Fact]
    public void CheckpointsKeepConversionsWaitingToBeRead()
    {
        Gpl951xx machine = SyntheticMachine.Create();
        machine.MicrophoneSignal = time => (short)(time / ConversionTicks % 30000);
        StartConversions(machine);
        machine.RunFrame();
        byte[] checkpoint = machine.CreateCheckpoint();
        ushort[] expected = ReadSixteen(machine);
        // The restoring host supplies another signal; conversions already made are kept.
        machine.MicrophoneSignal = _ => 0;

        Assert.True(machine.TryRestoreCheckpoint(checkpoint, out string? error), error);
        Assert.Equal(expected, ReadSixteen(machine));
    }

    [Fact]
    public void ARejectedCheckpointKeepsConversionsWaitingToBeRead()
    {
        Gpl951xx machine = SyntheticMachine.Create();
        machine.MicrophoneSignal = time => (short)(time / ConversionTicks % 30000);
        StartConversions(machine);
        machine.RunFrame();
        Gpl951xx copy = SyntheticMachine.Create();
        Assert.True(copy.TryRestoreCheckpoint(machine.CreateCheckpoint(), out string? copied), copied);
        byte[] damaged = CheckpointDamage.Overlong(machine.CreateCheckpoint());

        Assert.False(machine.TryRestoreCheckpoint(damaged, out string? error));
        Assert.Contains("hardware", error);
        Assert.Equal(ReadSixteen(copy), ReadSixteen(machine));
    }

    private static ushort[] ReadSixteen(Gpl951xx machine)
    {
        return Enumerable.Range(0, 16).Select(_ => machine.Bus.Read(0x79b4)).ToArray();
    }

    private static void StartConversions(Gpl951xx machine)
    {
        machine.Bus.Write(0x7a25, 0xfc18);
        machine.Bus.Write(0x7a21, 0x2060);
        machine.Bus.Write(0x79b0, 0x64ed);
    }
}
