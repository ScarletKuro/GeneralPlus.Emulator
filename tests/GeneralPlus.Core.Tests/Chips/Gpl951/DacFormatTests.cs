// SPDX-License-Identifier: GPL-2.0-or-later
using System.IO.Compression;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl951;

/// <summary>Words sent to the DACs are two's complement or offset binary, as channel A's control says for both.</summary>
public sealed class DacFormatTests
{
    [Theory]
    [InlineData(0x2800, 0x2000, 0x1234, 0xfffc, 0x1234, -4)]
    [InlineData(0x2000, 0x2000, 0x8000, 0x9234, 0, 0x1234)]
    [InlineData(0x2000, 0x2000, 0x0000, 0xffff, -32768, 32767)]
    // This bit of channel B's control is not a format.
    [InlineData(0x2000, 0x2800, 0x8000, 0x9234, 0, 0x1234)]
    public void ChannelASelectsTheFormatOfBoth(int controlA, int controlB, int wordA, int wordB, int left, int right)
    {
        Gpl951xx machine = SyntheticMachine.Create();
        Play(machine, controlA, controlB, wordA, wordB);
        Assert.Equal(((short)left, (short)right), (machine.Audio[^2], machine.Audio[^1]));
    }

    /// <summary>
    /// The file is a checkpoint the release wrote while unsigned silence was on channel A, which it took for
    /// the lowest level, and 0x9234 on channel B.
    /// </summary>
    [Fact]
    public void LevelsOfReleasedCheckpointsAreCorrected()
    {
        using Stream? file = typeof(DacFormatTests).Assembly.GetManifestResourceStream("release-4.0.0-preview.4.checkpoint.gz");
        Assert.NotNull(file);
        using var checkpoint = new MemoryStream();
        using (var decompressed = new GZipStream(file, CompressionMode.Decompress))
        {
            decompressed.CopyTo(checkpoint);
        }
        Gpl951xx machine = SyntheticMachine.Create();

        Assert.True(machine.TryRestoreCheckpoint(checkpoint.ToArray(), out string? error), error);
        machine.RunFrame();

        Assert.Equal((0, 0x1234), (machine.Audio[^2], machine.Audio[^1]));
    }

    [Fact]
    public void ACurrentCheckpointKeepsItsLevels()
    {
        Gpl951xx source = SyntheticMachine.Create();
        Play(source, 0x2000, 0x2000, 0x8000, 0x9234);
        Gpl951xx restored = SyntheticMachine.Create();

        Assert.True(restored.TryRestoreCheckpoint(source.CreateCheckpoint(), out string? error), error);
        restored.RunFrame();

        Assert.Equal((0, 0x1234), (restored.Audio[^2], restored.Audio[^1]));
    }

    private static void Play(Gpl951xx machine, int controlA, int controlB, int wordA, int wordB)
    {
        machine.Bus.Write(0x78f0, (ushort)controlA);
        machine.Bus.Write(0x78f8, (ushort)controlB);
        machine.Bus.Write(0x78f1, (ushort)wordA);
        machine.Bus.Write(0x78f9, (ushort)wordB);
        foreach (uint timer in new uint[] { 0x78e0, 0x78e8 })
        {
            machine.Bus.Write(timer + 2, 0xf448);
            machine.Bus.Write(timer, 0x2060);
        }
        machine.RunFrame();
    }
}
