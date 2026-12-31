// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.IO.Compression;
using GeneralPlus.Core.Chips.Gpl162;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

public sealed class DmaInterruptTests
{
    private const uint Control = 0x7a88;
    private const uint Status = 0x7abf;
    private const ushort Enabled = 0x0101;

    internal static Gpl162xx Chip()
    {
        var image = new byte[528];
        "PGandnandn"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x300);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(24), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(64), 0xee41); // jump to self
        return new Gpl162xx(image);
    }

    private static void Transfer(Gpl162xx chip)
    {
        chip.Write(0x7a89, 0x1000);
        chip.Write(0x7a8a, 0x1100);
        chip.Write(0x7a8b, 4);
    }

    [Fact]
    public void ClearingTheEnableBitEndsAPendingInterrupt()
    {
        Gpl162xx chip = Chip();
        chip.Write(Control, Enabled);
        Transfer(chip);
        Assert.NotEqual(0u, chip.Cpu.State.PendingInterrupts);

        chip.Write(Control, 0);

        Assert.Equal(0u, chip.Cpu.State.PendingInterrupts);
        Assert.Equal(2, chip.Read(Status));
    }

    [Fact]
    public void ResetAndRestoreReplaceWhichChannelsInterrupt()
    {
        Gpl162xx chip = Chip();
        byte[] quiet = chip.CreateCheckpoint();
        chip.Write(Control, Enabled);
        byte[] enabled = chip.CreateCheckpoint();

        chip.Reset();
        Assert.Equal(quiet, chip.CreateCheckpoint());
        Assert.True(chip.TryRestoreCheckpoint(enabled, out string? error), error);
        Assert.Equal(enabled, chip.CreateCheckpoint());
        Transfer(chip);
        Assert.NotEqual(0u, chip.Cpu.State.PendingInterrupts);
    }

    /// <summary>A checkpoint written by 4.0.0-rc.2.</summary>
    internal static byte[] ReleasedCheckpoint()
    {
        using Stream? file = typeof(DmaInterruptTests).Assembly
            .GetManifestResourceStream("release-4.0.0-rc.2.gpl162.dma.checkpoint.gz");
        Assert.NotNull(file);
        using var unzipped = new MemoryStream();
        using (var zipped = new GZipStream(file, CompressionMode.Decompress))
        {
            zipped.CopyTo(unzipped);
        }
        return unzipped.ToArray();
    }

    /// <summary>The release added a channel to those that interrupt only when its transfer finished; this one is under way.</summary>
    [Fact]
    public void ATransferSavedByAReleaseStillInterruptsAtItsEnd()
    {
        Gpl162xx chip = Chip();
        Assert.True(chip.TryRestoreCheckpoint(ReleasedCheckpoint(), out string? error), error);
        Assert.Equal(0u, chip.Cpu.State.PendingInterrupts);

        for (int frame = 0; frame < 2; frame++)
        {
            chip.RunFrame();
        }

        Assert.Equal(2, chip.Read(Status));
        Assert.NotEqual(0u, chip.Cpu.State.PendingInterrupts);
    }
}
