// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Storage;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl951;

public sealed class LifecycleTests
{
    private const uint RandomNumber = 0x70e0;
    private const uint WaitControl = 0x780c;
    // The high words of the DMA lengths: a random one exceeds the address space.
    private static readonly uint[] DmaLengths = [0x7a86, 0x7a8e, 0x7a96, 0x7a9e];
    private const uint SleepControl = 0x780d;

    private static Gpl951xx Machine()
    {
        Gpl951xx machine = SyntheticMachine.Create();
        machine.Reset();
        return machine;
    }

    private static Gpl951xx NoisyMachine(int seed)
    {
        Gpl951xx machine = Machine();
        int accepted = RegisterNoise.Write(machine.Bus.Write, seed, 0x7000, 0x7fff, [WaitControl, SleepControl, .. DmaLengths]);
        Assert.True(accepted > 0x1000);
        machine.Bus.Read(RandomNumber);
        machine.RunFrame();
        return machine;
    }

    [Theory]
    [InlineData(0x70e0)]
    [InlineData(0x70e1)]
    public void RandomWordsChangeOnEachReadAndRepeatAfterReset(uint register)
    {
        Gpl951xx machine = Machine();
        ushort[] Words() => Enumerable.Range(0, 8).Select(_ => machine.Bus.Read(register)).ToArray();
        ushort[] words = Words();
        Assert.All(words, word => Assert.True(word < 0x8000));
        Assert.True(words.Distinct().Count() > 1);
        machine.Reset();
        Assert.Equal(words, Words());
    }

    private static void AssertSameFuture(Gpl951xx expected, Gpl951xx actual)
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
        Gpl951xx machine = NoisyMachine(seed);
        Assert.NotEqual(Machine().CreateCheckpoint(), machine.CreateCheckpoint());

        machine.Reset();

        // The battery-backed clock and the panel's size outlast a reset.
        Gpl951xx fresh = Machine();
        fresh.ConfigureDisplay(machine.PanelWidth, machine.PanelHeight);
        machine.Rtc.Registers.CopyTo(fresh.Rtc.Registers, 0);
        using var saved = new SessionArchive();
        machine.Rtc.ArchiveCounters(saved);
        using var counters = new SessionArchive(saved.ToArray());
        fresh.Rtc.ArchiveCounters(counters);
        AssertSameFuture(fresh, machine);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void ACheckpointReplacesEverythingInARunningMachine(int seed)
    {
        Gpl951xx source = NoisyMachine(seed);
        Gpl951xx restored = NoisyMachine(seed + 100);

        Assert.True(restored.TryRestoreCheckpoint(source.CreateCheckpoint(), out string? error), error);

        AssertSameFuture(source, restored);
    }

    /// <summary>A time reported before the machine's clock was set back would hide input until it comes again.</summary>
    [Fact]
    public void ResetAndRestoreForgetHowLongInputsRest()
    {
        Gpl951xx machine = Machine();
        byte[] checkpoint = machine.CreateCheckpoint();
        machine.InputsRestUntil = ulong.MaxValue;
        machine.Reset();
        Assert.Equal(0ul, machine.InputsRestUntil);

        machine.InputsRestUntil = ulong.MaxValue;
        Assert.True(machine.TryRestoreCheckpoint(checkpoint, out string? error), error);
        Assert.Equal(0ul, machine.InputsRestUntil);
    }
}
