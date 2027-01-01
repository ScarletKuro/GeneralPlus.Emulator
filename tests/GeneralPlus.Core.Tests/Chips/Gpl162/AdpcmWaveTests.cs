// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

public sealed class AdpcmWaveTests
{
    /// <summary>A file with a chunk to pass over and one block for each given one.</summary>
    private static byte[] File(int channels, params byte[][] blocks)
    {
        byte[] data = [.. blocks.SelectMany(block => block)];
        var format = new byte[20];
        BinaryPrimitives.WriteUInt16LittleEndian(format, 2);
        BinaryPrimitives.WriteUInt16LittleEndian(format.AsSpan(2), (ushort)channels);
        BinaryPrimitives.WriteUInt16LittleEndian(format.AsSpan(12), (ushort)blocks[0].Length);
        return
        [
            .. "RIFF\0\0\0\0WAVE"u8, .. Chunk("fmt "u8, format), .. Chunk("fact"u8, [1, 2, 3, 4, 5, 0]), .. Chunk("data"u8, data)
        ];
    }

    private static byte[] Chunk(ReadOnlySpan<byte> name, byte[] contents)
    {
        var size = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(size, contents.Length);
        return [.. name, .. size, .. contents];
    }

    private static short[] Play(byte[] file)
    {
        var wave = new AdpcmWave(file);
        wave.Start(0);
        int count = wave.CountSamples();
        var samples = new List<short>();
        while (!wave.Finished)
        {
            samples.Add(wave.Next());
        }
        Assert.Equal(0, wave.Next());
        Assert.Equal(samples.Count, count);
        return [.. samples];
    }

    [Fact]
    public void SamplesFollowTheFormat()
    {
        // Predictor 1, step 16, newest sample 100, oldest 50; then nibbles 1, f, 7 and 0.
        byte[] first = [1, 16, 0, 100, 0, 50, 0, 0x1f, 0x70];
        // Predictor 0 repeats the last sample; a step of 0x7fff clips.
        byte[] second = [0, 0xff, 0x7f, 1, 0, 2, 0, 0x28, 0x00];

        // 2 x 100 - 50 + 16; 2 x 166 - 100 - 16 (the step stays at its smallest); ...
        Assert.Equal([50, 100, 166, 216, 378, 540, 2, 1, 32767, -32768, -32768, -32768], Play(File(1, first, second)));
    }

    [Fact]
    public void OnlyMonoSoundsInTheImagePlay()
    {
        byte[] block = [0, 16, 0, 1, 0, 2, 0, 0x11];
        Assert.NotEmpty(Play(File(1, block)));
        Assert.Empty(Play(File(2, block)));
        Assert.Empty(Play(File(1, block)[..^1]));
        var wave = new AdpcmWave(File(1, block));
        wave.Start(long.MaxValue);
        Assert.True(wave.Finished);
    }
}
