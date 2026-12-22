// SPDX-License-Identifier: GPL-2.0-or-later
using Xunit;

namespace GeneralPlus.Player.Tests;

public sealed class AudioStreamBufferTests
{
    private const int FrameSamples = 48000 / 30 * 2;

    [Fact]
    public void PlaybackWaitsForEnoughSoundThenKeepsItsOrder()
    {
        var buffer = new AudioStreamBuffer();
        short[] output = new short[512];
        buffer.Write(Ramp(0, FrameSamples));
        buffer.Read(output);
        Assert.All(output, sample => Assert.Equal(0, sample));

        buffer.Write(Ramp(FrameSamples, FrameSamples));
        buffer.Write(Ramp(FrameSamples * 2, FrameSamples));
        short[] played = new short[FrameSamples * 3];
        buffer.Read(played);
        // Past the fade-in, samples come back exactly as written, also across the buffer's end.
        Assert.Equal(Ramp(0, FrameSamples * 3)[256..], played[256..]);
        Assert.Equal(0, buffer.Underruns);
    }

    [Fact]
    public void RunningDryFadesOutAndWaitsAgain()
    {
        var buffer = new AudioStreamBuffer();
        short[] loud = new short[FrameSamples * 3];
        Array.Fill(loud, (short)12800);
        buffer.Write(loud);
        short[] output = new short[loud.Length + 1024];
        buffer.Read(output);
        Assert.Equal(1, buffer.Underruns);
        for (int index = 2; index < output.Length; index++)
        {
            Assert.InRange(Math.Abs(output[index] - output[index - 2]), 0, 101);
        }
        Assert.Equal(0, output[^1]);

        buffer.Write(loud.AsSpan(0, FrameSamples));
        buffer.Read(output);
        Assert.All(output, sample => Assert.Equal(0, sample));
    }

    [Fact]
    public void SoundThatDoesNotFitReplacesWhatIsQueued()
    {
        var buffer = new AudioStreamBuffer();
        for (int frame = 0; frame < 8; frame++)
        {
            buffer.Write(Ramp(0, FrameSamples));
        }
        buffer.Clear();
        short[] output = new short[512];
        buffer.Read(output);
        Assert.All(output, sample => Assert.Equal(0, sample));
        Assert.Throws<ArgumentException>(() => buffer.Write(new short[3]));
        Assert.Throws<ArgumentException>(() => buffer.Read(new short[3]));
    }

    private static short[] Ramp(int start, int count)
    {
        return [.. Enumerable.Range(start, count).Select(value => (short)(value % 30000))];
    }
}
