// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics.CodeAnalysis;
using System.Buffers.Binary;
using System.Reflection;
using NAudio.Wave;

namespace GeneralPlus.Desktop.Tests;

internal static class AudioStreamTests
{
    public static void Run()
    {
        Type type = Assembly.Load("GeneralPlus.Desktop").GetType("GeneralPlus.Desktop.AudioStreamBuffer", true)!;
        object stream = Activator.CreateInstance(type)!;
        var provider = (IWaveProvider)stream;
        var addCount = type.GetMethod("AddSamples")!.CreateDelegate<Action<byte[], int>>(stream);
        void add(byte[] samples) => addCount(samples, samples.Length);
        var clear = type.GetMethod("Clear")!.CreateDelegate<Action>(stream);
        var output = new byte[48000 * 4 * 20 / 1000];

        add(Constant(40, 30000, -28000));
        Expect(provider.Read(output, 0, output.Length) == output.Length && output.All(value => value == 0),
            "Startup waits for a jitter reserve without consuming a short first submission.");
        add(Constant(80, 30000, -28000));
        provider.Read(output, 0, output.Length);
        Expect(Left(output, 0) == 0 && Left(output, 959) == 30000 && Right(output, 959) == -28000,
            "Playback fades in and retains both signed stereo channels.");
        Expect(MaximumStep(output, 0) < 250, "Starting playback does not introduce a full-scale discontinuity.");

        for (int block = 0; block < 5; block++)
        {
            provider.Read(output, 0, output.Length);
            Expect(Left(output, 959) == 30000, "The reserve covers delayed UI submissions.");
        }
        provider.Read(output, 0, output.Length);
        Expect(MaximumStep(output, 30000) < 250 && Left(output, 959) == 0,
            "A real underrun tapers the last sample to silence instead of abruptly zero-padding it.");
        Expect((long)type.GetProperty("Underruns")!.GetValue(stream)! == 1,
            "A starvation episode is recorded once.");

        add(Constant(40, -30000, 28000));
        provider.Read(output, 0, output.Length);
        Expect(output.All(value => value == 0), "A short refill does not repeatedly restart and stutter.");
        add(Constant(80, -30000, 28000));
        provider.Read(output, 0, output.Length);
        Expect(MaximumStep(output, 0) < 250 && Left(output, 959) == -30000,
            "Playback resumes smoothly after the reserve is restored.");
        clear();
        provider.Read(output, 0, output.Length);
        Expect(MaximumStep(output, -30000) < 250 && Left(output, 959) == 0,
            "Clearing for pause or ROM selection also fades to silence.");

        add(Constant(120, -30000, 28000));
        provider.Read(output, 0, output.Length);
        add(Constant(240, 30000, -28000));
        provider.Read(output, 0, output.Length);
        Expect(MaximumStep(output, -30000) < 500 && Left(output, 959) == 30000,
            "A bounded-queue resynchronization blends from the last output sample.");
        Console.WriteLine("PASS: audio jitter reserve, stereo, underrun, refill, pause and overflow checks.");
    }

    private static byte[] Constant(int milliseconds, short left, short right)
    {
        var samples = new byte[48000 * 4 * milliseconds / 1000];
        for (int offset = 0; offset < samples.Length; offset += 4)
        {
            BinaryPrimitives.WriteInt16LittleEndian(samples.AsSpan(offset), left);
            BinaryPrimitives.WriteInt16LittleEndian(samples.AsSpan(offset + 2), right);
        }
        return samples;
    }

    private static int Left(byte[] samples, int frame)
    {
        return BinaryPrimitives.ReadInt16LittleEndian(samples.AsSpan(frame * 4));
    }

    private static int Right(byte[] samples, int frame)
    {
        return BinaryPrimitives.ReadInt16LittleEndian(samples.AsSpan(frame * 4 + 2));
    }

    private static int MaximumStep(byte[] samples, int previous)
    {
        int maximum = 0;
        for (int frame = 0; frame < samples.Length / 4; frame++)
        {
            int current = Left(samples, frame);
            maximum = Math.Max(maximum, Math.Abs(current - previous));
            previous = current;
        }
        return maximum;
    }

    private static void Expect([DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition)
        {
            throw new Exception(message);
        }
    }
}
