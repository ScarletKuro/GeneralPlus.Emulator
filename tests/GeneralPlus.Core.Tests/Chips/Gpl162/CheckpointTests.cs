// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.IO.Compression;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

public sealed class CheckpointTests
{
    private const int Clock = 0x0008;
    private const int Data = 0x0010;

    private static byte[] Image()
    {
        var image = new byte[2 * 528];
        "PGandnandn"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x300);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(24), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(64), 0xee41); // jump to self
        for (int i = 528; i < image.Length; i++)
        {
            image[i] = (byte)(i * 7);
        }
        return image;
    }

    private static Gpl162xx Chip(byte[]? image = null, byte fill = 0x5a)
    {
        var contents = new byte[1024];
        Array.Fill(contents, fill);
        var chip = new Gpl162xx(image ?? Image());
        chip.ConnectEeprom(new SerialEeprom(contents), port: 3, clock: 3, data: 4);
        return chip;
    }

    /// <summary>Drives the EEPROM's open-drain lines as firmware does, through the direction register.</summary>
    private static void Lines(Gpl162xx chip, bool clock, bool data)
    {
        chip.Write(0x787b, Clock | Data);
        chip.Write(0x787a, (ushort)((clock ? 0 : Clock) | (data ? 0 : Data)));
    }

    /// <summary>Starts a transfer and leaves the device acknowledging its address, holding the data line low.</summary>
    private static void AddressEeprom(Gpl162xx chip)
    {
        Lines(chip, true, true);
        Lines(chip, true, false);
        Lines(chip, false, false);
        for (int bit = 7; bit >= 0; bit--)
        {
            bool level = ((0xa0 >> bit) & 1) != 0;
            Lines(chip, false, level);
            Lines(chip, true, level);
            Lines(chip, false, level);
        }
        Lines(chip, false, true);
        Lines(chip, true, true);
    }

    /// <summary>A machine with every peripheral in the middle of something.</summary>
    private static Gpl162xx BusyChip()
    {
        Gpl162xx chip = Chip();
        chip.Write(0x78ca, 0xffcd); // timer B
        chip.Write(0x78c8, 0x6062);
        chip.Write(0x78b1, 0x6001); // timebase B
        chip.Write(0x7062, 1);
        chip.Write(0x78e2, 0xf448); // timer E clocks the DACs
        chip.Write(0x78e0, 0x2060);
        chip.Write(0x78f0, 0x6800);
        // Channel 1 feeds DAC A from external memory, a word per request.
        for (uint i = 0; i < 0x4000; i++)
        {
            chip.Write(0x120000 + i, (ushort)(i * 5));
        }
        chip.Write(0x7a89, 0);
        chip.Write(0x7a8c, 0x12);
        chip.Write(0x7a8a, 0x78f1);
        chip.Write(0x7a8d, 0);
        chip.Write(0x7a8e, 0);
        chip.Write(0x7a8b, 0x3000);
        chip.Write(0x7a88, 0x0145);
        chip.Write(0x7300, 0x7c00);
        chip.Write(0x7400, 0x1234);
        chip.Write(0x7851, 1); // NAND, part way through a page
        chip.Write(0x7852, 0);
        chip.Write(0x7853, 0);
        chip.Read(0x7854);
        chip.Read(0x70e0);
        AddressEeprom(chip);
        chip.RunFrame();
        return chip;
    }

    [Fact]
    public void ARestoredMachineContinuesExactlyAsTheOriginal()
    {
        Gpl162xx original = BusyChip();
        byte[] checkpoint = original.CreateCheckpoint();
        Assert.Equal(checkpoint, original.CreateCheckpoint());
        Gpl162xx restored = Chip();
        Assert.True(restored.TryRestoreCheckpoint(checkpoint, out string? error), error);
        Assert.Equal(checkpoint, restored.CreateCheckpoint());
        Assert.Equal(original.Pixels, restored.Pixels);
        Assert.Empty(restored.Audio);

        // The EEPROM still holds the line for its acknowledge.
        Assert.Equal(0, original.Read(0x7878) & Data);
        Assert.Equal(0, restored.Read(0x7878) & Data);
        Assert.Equal(original.Read(0x7854), restored.Read(0x7854));
        Assert.Equal(original.Read(0x70e0), restored.Read(0x70e0));
        bool audible = false;
        for (int frame = 0; frame < 4; frame++)
        {
            original.RunFrame();
            restored.RunFrame();
            Assert.Equal(original.Audio, restored.Audio);
            Assert.Equal(original.Pixels, restored.Pixels);
            Assert.Equal(original.CreateDiagnosticState(), restored.CreateDiagnosticState());
            audible |= original.Audio.Any(sample => sample != 0);
        }
        Assert.True(audible);
        Assert.Equal(original.CreateCheckpoint(), restored.CreateCheckpoint());
    }

    [Fact]
    public void SteppingAndRunningReachTheSameState()
    {
        Gpl162xx run = Chip();
        Gpl162xx stepped = Chip();
        for (int frame = 0; frame < 2; frame++)
        {
            run.RunFrame();
            while (stepped.Cycles < run.Cycles)
            {
                stepped.StepInstruction();
            }
            Assert.Equal(run.Audio, stepped.Audio);
            Assert.Equal(run.Pixels, stepped.Pixels);
            Assert.Equal(run.CreateCheckpoint(), stepped.CreateCheckpoint());
        }
    }

    // 0x7100-0x71ff held one set of words in released saves; the bank register now selects two.
    [Fact]
    public void AReleasedCheckpointGivesBothVideoBanksItsSharedWords()
    {
        Gpl162xx source = BusyChip();
        source.Write(0x7100, 0x1234);
        byte[] released = source.CreateCheckpoint(Gpl162xx.ReleasedCheckpointVersions[0]);
        Gpl162xx restored = Chip();

        Assert.True(restored.TryRestoreCheckpoint(released, out string? error), error);

        Assert.Equal(0x1234, restored.Read(0x7100));
        restored.Write(0x707e, 1);
        Assert.Equal(0x1234, restored.Read(0x7100));
    }

    [Fact]
    public void TheVideoBanksAreSeparateAndSaved()
    {
        Gpl162xx source = BusyChip();
        source.Write(0x7100, 0x1111);
        source.Write(0x707e, 1);
        source.Write(0x7100, 0x2222);
        Gpl162xx restored = Chip();

        Assert.True(restored.TryRestoreCheckpoint(source.CreateCheckpoint(), out string? error), error);

        Assert.Equal(0x2222, restored.Read(0x7100));
        restored.Write(0x707e, 0);
        Assert.Equal(0x1111, restored.Read(0x7100));
    }

    [Fact]
    public void ResetClearsBothVideoBanks()
    {
        Gpl162xx chip = Chip();
        chip.Write(0x7100, 0x1111);
        chip.Write(0x707e, 1);
        chip.Write(0x7100, 0x2222);

        chip.Reset();

        Assert.Equal(0, chip.Read(0x7100));
        chip.Write(0x707e, 1);
        Assert.Equal(0, chip.Read(0x7100));
    }

    [Fact]
    public void PeekShowsTheSelectedVideoBank()
    {
        Gpl162xx chip = Chip();
        chip.Write(0x7100, 0x1111);
        chip.Write(0x71ff, 0x3333);
        chip.Write(0x707e, 1);
        chip.Write(0x7100, 0x2222);

        Assert.Equal(0x2222, chip.Peek(0x7100));
        Assert.Equal(0, chip.Peek(0x71ff));
        chip.Write(0x707e, 0);
        Assert.Equal(0x1111, chip.Peek(0x7100));
        Assert.Equal(0x3333, chip.Peek(0x71ff));
    }

    // Firmware writes the widths with the register still at the sprite memory's second bank.
    [Fact]
    public void LineWidthsHaveNoSecondBank()
    {
        Gpl162xx source = BusyChip();
        source.Write(0x707e, 1);
        source.Write(0x7200, 0x1111);
        source.Write(0x72ff, 0x2222);
        Gpl162xx restored = Chip();

        Assert.True(restored.TryRestoreCheckpoint(source.CreateCheckpoint(), out string? error), error);

        restored.Write(0x707e, 0);
        Assert.Equal((0x1111, 0x2222), (restored.Read(0x7200), restored.Peek(0x72ff)));
    }

    // The file is a checkpoint that release itself wrote after three frames, with channel 1 playing a looped tone.
    [Fact]
    public void ACheckpointWrittenByAReleaseRestoresAndPlaysOn()
    {
        using Stream? file = typeof(CheckpointTests).Assembly
            .GetManifestResourceStream("release-4.0.0-preview.2.gpl162.checkpoint.gz");
        Assert.NotNull(file);
        using var checkpoint = new MemoryStream();
        using (var decompressed = new GZipStream(file, CompressionMode.Decompress))
        {
            decompressed.CopyTo(checkpoint);
        }
        var chip = new Gpl162xx(Image()[..528]);

        Assert.True(chip.TryRestoreCheckpoint(checkpoint.ToArray(), out string? error), error);

        Assert.Equal(3ul, chip.Frames);
        Assert.Equal(0x162ul, chip.BoardIdentity);
        Assert.Equal(0xbeef, chip.Read(0x130000));
        Assert.Equal(0x7c00, chip.Read(0x7300));
        Assert.Equal(0x1234, chip.Read(0x7400));
        // Both video banks hold what the release kept in one.
        Assert.Equal(0x4567, chip.Read(0x7101));
        chip.Write(0x707e, 1);
        Assert.Equal(0x4567, chip.Read(0x7101));
        chip.RunFrame();
        Assert.Equal(4ul, chip.Frames);
        Assert.Contains(chip.Audio, sample => sample != 0);
    }

    // The file is a checkpoint that release itself wrote after three frames of a program that loops in place,
    // after 141542 random numbers, when half of its generator's state is zero.
    [Fact]
    public void ACheckpointOfTheReleaseWithBothVideoBanksRestores()
    {
        using Stream? file = typeof(CheckpointTests).Assembly
            .GetManifestResourceStream("release-4.0.0-preview.3.gpl162.checkpoint.gz");
        Assert.NotNull(file);
        using var checkpoint = new MemoryStream();
        using (var decompressed = new GZipStream(file, CompressionMode.Decompress))
        {
            decompressed.CopyTo(checkpoint);
        }
        var image = new byte[528];
        "PGandnandn"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x300);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(24), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(64), 0xee41);
        var chip = new Gpl162xx(image);

        Assert.True(chip.TryRestoreCheckpoint(checkpoint.ToArray(), out string? error), error);

        Assert.Equal(3ul, chip.Frames);
        Assert.Equal(0x162ul, chip.BoardIdentity);
        Assert.Equal(0x2222, chip.Read(0x7101));
        chip.Write(0x707e, 0);
        Assert.Equal(0x1111, chip.Read(0x7101));
        Assert.NotEqual(0, chip.Read(0x70e0));
        Assert.NotEqual(0, chip.Read(0x70e1));
        chip.RunFrame();
        Assert.Equal(4ul, chip.Frames);
    }

    [Fact]
    public void ARejectedCheckpointLeavesTheMachineRunningAsBefore()
    {
        byte[] checkpoint = BusyChip().CreateCheckpoint();
        Gpl162xx chip = Chip();
        chip.RunFrame();
        byte[] before = chip.CreateCheckpoint();

        void Rejects(byte[] file, string reason)
        {
            Assert.False(chip.TryRestoreCheckpoint(file, out string? error));
            Assert.Contains(reason, error);
            Assert.Equal(before, chip.CreateCheckpoint());
        }

        Rejects([], "incompatible");
        Rejects(Changed(checkpoint, 0), "incompatible");
        Rejects(Changed(checkpoint, 9), "incompatible"); // version 259
        Rejects(checkpoint[..^1], "length");
        Rejects(Changed(checkpoint, CheckpointFile.HeaderSize + 1000), "checksum");
        Rejects(new byte[Gpl162xx.MaximumCheckpointSize + 1], "maximum");
        // A payload cut short behind a header that matches it.
        Rejects(Rewrap(checkpoint, state => state[..^100]), "end of");
        Rejects(Rewrap(checkpoint, state => [.. state, 0]), "hardware state");

        byte[] otherImage = Image();
        otherImage[600] ^= 1;
        Assert.False(Chip(otherImage).TryRestoreCheckpoint(checkpoint, out _));
        Assert.False(Chip(fill: 0x5b).TryRestoreCheckpoint(checkpoint, out _));
        Assert.False(new Gpl162xx(Image()).TryRestoreCheckpoint(checkpoint, out _));
    }

    [Fact]
    public void ImpossibleClocksAreRejectedInsteadOfStallingTheChip()
    {
        Gpl162xx source = Chip();
        source.RunFrame();
        byte[] checkpoint = source.CreateCheckpoint();
        // The cycle counter follows 24 registers, 16 flag words, two shift buffers and the pipeline history.
        byte[] cycles = BitConverter.GetBytes((long)source.Cycles);
        int offset = checkpoint.AsSpan().IndexOf(cycles);
        Assert.InRange(offset, CheckpointFile.HeaderSize, CheckpointFile.HeaderSize + 400);
        foreach (long wrong in new[] { -1L, 0L, long.MaxValue })
        {
            byte[] damaged = Rewrap(checkpoint, state =>
            {
                BitConverter.GetBytes(wrong).CopyTo(state, offset - CheckpointFile.HeaderSize);
                return state;
            });
            Assert.False(Chip().TryRestoreCheckpoint(damaged, out string? error));
            Assert.Contains("hardware state", error);
        }
    }

    private static byte[] Changed(byte[] file, int offset)
    {
        byte[] changed = file.ToArray();
        changed[offset] ^= 1;
        return changed;
    }

    /// <summary>Changes the state and gives it a header with the right length and checksum.</summary>
    private static byte[] Rewrap(byte[] file, Func<byte[], byte[]> change)
    {
        byte[] state = change(file[CheckpointFile.HeaderSize..]);
        return CheckpointFile.Create(file.AsSpan(0, 8), BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(8)),
            BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan(12)), BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan(20)), state);
    }
}
